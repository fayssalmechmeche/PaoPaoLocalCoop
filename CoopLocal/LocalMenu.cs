using System;
using HarmonyLib;
using PawPaw.Game.Services.Network.Modules.Lobby;
using PawPaw.Game.Systems.GameModals;
using PawPaw.UI.Common.Navigation;
using PawPaw.UI.Common.PawButton.Core;
using PawPaw.UI.Menu.Main;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

namespace CoopLocal;

// "Local co-op" entry in the main menu, below "Co-op".
// It opens the game's Co-op tab, whose two buttons become:
//  - "Host": the solo mode world selection screen (existing or new world), then a local game;
//  - "Join": waits until a local game is open in the other window, then joins it.
// The regular "Co-op" button restores the original (online) Co-op tab.
// On a normal launch, the two buttons are "Play", which opens the two co-op windows (see Launcher), and "Options"
// (see OptionsMenu).
public static class LocalMenu
{
    private static UIMenuView _menu;
    private static PawButton _localButton;
    private static bool _localTab;      // the Co-op tab is shown in "local co-op" mode
    private static bool _hostPending;   // the next selected world opens a local game
    private static float _findTimer;
    private static GameModal _joinModal;
    private static Session.JoinState _lastJoin = Session.JoinState.Idle;

    private static BepInEx.Logging.ManualLogSource Log => Plugin.Instance.Log;

    // ---------------------------------------------------------------- texts

    private static bool French
    {
        get
        {
            try { return LocalizationSettings.SelectedLocale?.Identifier.Code?.StartsWith("fr") ?? false; }
            catch { return false; }
        }
    }

    internal static string T(string fr, string en) => French ? fr : en;

    // ---------------------------------------------------------------- installation

    public static void Apply()
    {
        try
        {
            var h = new Harmony("local.paopao.cooplocal.menu");
            void Pre(string method, string prefix) =>
                h.Patch(AccessTools.Method(typeof(UIMenuView), method), prefix: new HarmonyMethod(typeof(LocalMenu), prefix));
            Pre(nameof(UIMenuView.PrepareGame), nameof(PrepareGamePrefix));
            Pre(nameof(UIMenuView.CreateLobby), nameof(CreateLobbyPrefix));
            Pre(nameof(UIMenuView.ShowLobbies), nameof(ShowLobbiesPrefix));
            Pre(nameof(UIMenuView.OnCoopGameClicked), nameof(LeaveLocalPrefix));
            Pre(nameof(UIMenuView.OnSingleGameClicked), nameof(LeaveLocalPrefix));
            h.Patch(AccessTools.Method(typeof(UIMenuView), nameof(UIMenuView.SwitchTab)),
                postfix: new HarmonyMethod(typeof(LocalMenu), nameof(SwitchTabPostfix)));
            Log.LogInfo("Menu: \"Local co-op\" entry ready");
        }
        catch (Exception e) { Log.LogError("Menu: " + e); }
    }

    public static void Tick(float dt)
    {
        try
        {
            TickMenu(dt);
            TickSelection(dt);
            if (!Role.Active) { OptionsMenu.Tick(dt); return; }
            TickJoin();
            if (Session.Error != "")
            {
                ShowMessage(Session.Join == Session.JoinState.Failed
                    ? T("Aucune partie locale trouvée.\n\nDans l'autre fenêtre, choisis Coop locale > Héberger, puis réessaie.",
                        "No local game found.\n\nIn the other window, choose Local co-op > Host, then try again.")
                    : T("La partie locale n'a pas pu s'ouvrir.\n\n", "The local game could not be opened.\n\n") + Session.Error);
                Session.ClearError();
            }
        }
        catch (Exception e) { Log.LogError("Menu: " + e.Message); }
    }

    private static void TickMenu(float dt)
    {
        if (_localButton != null) return;
        _findTimer -= dt;
        if (_findTimer > 0f) return;
        _findTimer = 1f;
        _menu = UnityEngine.Object.FindObjectOfType<UIMenuView>();
        if (_menu == null || _menu._coopButton == null) return;
        CreateButton();
    }

    private static void CreateButton()
    {
        var coop = _menu._coopButton;
        _localTab = false;
        _localButton = CloneButton(coop, "CoopLocalButton", OnLocalClicked);
        _localButton.transform.SetSiblingIndex(coop.transform.GetSiblingIndex() + 1);
        SetLabel(_localButton.gameObject, T("Coop locale", "Local co-op"));
        TightenMenu(coop.transform);
        if (!Role.Active) OptionsMenu.Build(_menu);
        Log.LogInfo("Menu: \"Local co-op\" button added");
    }

    // Copy of a menu button, next to the original, with its own action.
    public static PawButton CloneButton(PawButton source, string name, Action click)
    {
        var go = UnityEngine.Object.Instantiate(source.gameObject, source.transform.parent);
        go.name = name;
        var button = go.GetComponent<PawButton>();
        // The copy keeps the actions registered in the game's editor: we disable them and add ours.
        var clicked = button.Clicked;
        for (int i = 0; i < clicked.GetPersistentEventCount(); i++) clicked.SetPersistentListenerState(i, UnityEventCallState.Off);
        clicked.RemoveAllListeners();
        clicked.AddListener((UnityAction)(Action)(() =>
        {
            try { click(); }
            catch (Exception e) { Log.LogError($"Menu: {name}: {e}"); }
        }));
        return button;
    }

    // One more entry pushes "Quit" under the news banners on a 16:9 screen: bring the entries 10% closer.
    private static void TightenMenu(Transform entry)
    {
        var layout = entry.parent.GetComponent<VerticalLayoutGroup>();
        if (layout == null) { Log.LogWarning("Menu: no vertical layout, spacing unchanged"); return; }
        float step = entry.GetComponent<RectTransform>().rect.height + layout.spacing;
        layout.spacing -= step * 0.1f;
    }

    // ---------------------------------------------------------------- labels

    public static void SetLabel(GameObject go, string text)
    {
        foreach (var loc in go.GetComponentsInChildren<LocalizeStringEvent>(true)) loc.enabled = false;
        foreach (var tmp in go.GetComponentsInChildren<TMP_Text>(true)) tmp.text = text;
    }

    private static void RestoreLabel(GameObject go)
    {
        foreach (var loc in go.GetComponentsInChildren<LocalizeStringEvent>(true))
        {
            loc.enabled = true;
            loc.RefreshString();
        }
    }

    private static void EnterLocalTab()
    {
        _localTab = true;
        SetLabel(_menu._createLobbyButton.gameObject, Role.Active ? T("Héberger", "Host") : T("Jouer", "Play"));
        SetLabel(_menu._findLobbyButton.gameObject, Role.Active ? T("Rejoindre", "Join") : T("Options", "Options"));
        try { _menu._networkModeSwitcher?.SetShown(false); } // Steam / Epic: online co-op only
        catch (Exception e) { Log.LogWarning("Menu: network mode: " + e.Message); }
    }

    private static void LeaveLocalTab()
    {
        if (!_localTab) return;
        _localTab = false;
        OptionsMenu.Hide();
        if (_menu == null) return;
        RestoreLabel(_menu._createLobbyButton.gameObject);
        RestoreLabel(_menu._findLobbyButton.gameObject);
    }

    // ---------------------------------------------------------------- actions

    private static void OnLocalClicked()
    {
        try
        {
            if (_menu == null) return;
            _hostPending = false;
            _menu.SwitchTab(UIMenuView.UIMenuTabs.Coop);
            EnterLocalTab();
        }
        catch (Exception e) { Log.LogError("Menu: " + e); }
    }

    private static void OnHostClicked()
    {
        if (Session.HostAvailable())
        {
            ShowMessage(T("Une partie locale est déjà ouverte dans l'autre fenêtre : choisis Rejoindre.",
                          "A local game is already open in the other window: choose Join."));
            return;
        }
        // Same screen as Solo > Load: pick an existing world or create a new one.
        _hostPending = true;
        _menu.LoadGame();
    }

    private static void OnJoinClicked()
    {
        _hostPending = false;
        Session.StartJoin();
        _joinModal = new GameModal();
        _joinModal.SetHeader(T("Coop locale", "Local co-op"));
        _joinModal.SetContent(T("Recherche d'une partie locale...\n\nDans l'autre fenêtre : Coop locale > Héberger.",
                                "Looking for a local game...\n\nIn the other window: Local co-op > Host."));
        _joinModal.SetButtonResult(GameModalButtons.Cancel, (Il2CppSystem.Action)(Action)(() =>
        {
            Session.CancelJoin();
            HideJoinModal();
        }));
        _joinModal.Build();
        _lastJoin = Session.Join;
    }

    private static void TickJoin()
    {
        if (Session.Join == _lastJoin) return;
        _lastJoin = Session.Join;
        if (Session.Join == Session.JoinState.Connected || Session.Join == Session.JoinState.Failed) HideJoinModal();
    }

    private static void HideJoinModal()
    {
        try { _joinModal?.Hide(); } catch { }
        _joinModal = null;
    }

    // After a dialog, the gamepad can be left with nothing selected: select the entry that opened it again.
    private static float _selectionTimer;
    private static void RestoreSelection() => _selectionTimer = 0.3f;

    private static void TickSelection(float dt)
    {
        if (_selectionTimer <= 0f || (_selectionTimer -= dt) > 0f || !_localTab || _menu == null) return;
        var selected = EventSystem.current?.currentSelectedGameObject;
        if (selected != null && selected.activeInHierarchy) return;
        _menu._createLobbyButton.GetComponent<NavigationElement>()?.Select();
    }

    // Normal launch, two screens or more: split screen or one screen per player.
    public static void AskLayout(Action<bool> open)
    {
        var m = new GameModal();
        m.SetHeader(T("Coop locale", "Local co-op"));
        m.SetContent(T("Plusieurs écrans sont branchés. Comment voulez-vous jouer ?\n\n(Pour ne plus voir cette question : Coop locale > Options)",
                       "Several screens are connected. How do you want to play?\n\n(To stop being asked: Local co-op > Options)"));
        void Button(GameModalButtons button, string text, Action action)
        {
            m.SetButtonResult(button, (Il2CppSystem.Action)(Action)(() => { m.Hide(); RestoreSelection(); action?.Invoke(); }));
            m.SetButtonText(button, text);
        }
        Button(GameModalButtons.Yes, T("Écran partagé", "Split screen"), () => open(false));
        Button(GameModalButtons.No, T("Un écran chacun", "One screen each"), () => open(true));
        Button(GameModalButtons.Cancel, T("Annuler", "Cancel"), null);
        m.Build();
    }

    // World with two characters for the host: the solo one, and the one used in local co-op before 0.4.0.
    public static void AskCharacter(Action<bool> choose)
    {
        var m = new GameModal();
        m.SetHeader(T("Coop locale", "Local co-op"));
        m.SetContent(T("Ce monde contient deux personnages pour toi : celui du solo, et celui d'une ancienne version de la coop locale.\n\nLequel veux-tu jouer ? Il servira en solo et en coop. L'autre est conservé.",
                       "This world has two characters for you: the solo one, and one from an older version of local co-op.\n\nWhich one do you want to play? It will be used in solo and co-op. The other one is kept."));
        void Button(GameModalButtons button, string text, Action action)
        {
            m.SetButtonResult(button, (Il2CppSystem.Action)(Action)(() => { m.Hide(); RestoreSelection(); action?.Invoke(); }));
            m.SetButtonText(button, text);
        }
        Button(GameModalButtons.Yes, T("Solo", "Solo"), () => choose(false));
        Button(GameModalButtons.No, T("Ancienne coop", "Older co-op"), () => choose(true));
        Button(GameModalButtons.Cancel, T("Annuler", "Cancel"), null);
        m.Build();
    }

    // The chosen screen is no longer connected: play on the others, or go and choose again.
    public static void AskMissingScreen(string missing, Action play)
    {
        var m = new GameModal();
        m.SetHeader(T("Coop locale", "Local co-op"));
        m.SetContent(T($"L'écran choisi n'est plus branché ({missing}).", $"The chosen screen is no longer connected ({missing})."));
        m.SetButtonResult(GameModalButtons.Yes, (Il2CppSystem.Action)(Action)(() => { m.Hide(); play(); }));
        m.SetButtonText(GameModalButtons.Yes, T("Jouer quand même", "Play anyway"));
        m.SetButtonResult(GameModalButtons.Cancel, (Il2CppSystem.Action)(Action)(() => { m.Hide(); RestoreSelection(); }));
        m.SetButtonText(GameModalButtons.Cancel, T("Annuler", "Cancel"));
        m.Build();
    }

    public static void ShowMessage(string text)
    {
        var m = new GameModal();
        m.SetHeader(T("Coop locale", "Local co-op"));
        m.SetContent(text);
        m.SetButtonResult(GameModalButtons.Ok, (Il2CppSystem.Action)(Action)(() => { m.Hide(); RestoreSelection(); }));
        m.Build();
    }

    // ---------------------------------------------------------------- game menu patches

    // World selected (or created) after "Host": local game instead of the solo game.
    private static bool PrepareGamePrefix(bool overNetwork, string worldId)
    {
        if (!_hostPending) return true;
        _hostPending = false;
        Log.LogInfo($"Menu: Host -> world {worldId} (the game requested network={overNetwork})");
        Session.HostWorld(worldId, "");
        return false;
    }

    private static bool CreateLobbyPrefix()
    {
        if (!_localTab) return true;
        try { if (Role.Active) OnHostClicked(); else Launcher.OnPlayClicked(); } catch (Exception e) { Log.LogError("Menu: " + e); }
        return false;
    }

    private static bool ShowLobbiesPrefix()
    {
        if (!_localTab) return true;
        try { if (Role.Active) OnJoinClicked(); else OptionsMenu.Show(); } catch (Exception e) { Log.LogError("Menu: " + e); }
        return false;
    }

    // Solo or Co-op (online): leave local co-op mode.
    private static void LeaveLocalPrefix()
    {
        _hostPending = false;
        LeaveLocalTab();
    }

    private static void SwitchTabPostfix(UIMenuView.UIMenuTabs newTab)
    {
        if (newTab != UIMenuView.UIMenuTabs.Coop) LeaveLocalTab();
    }
}
