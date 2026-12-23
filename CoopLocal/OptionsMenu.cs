using System;
using System.Collections.Generic;
using PawPaw.UI.Common.Navigation;
using PawPaw.UI.Common.PawButton.Core;
using PawPaw.UI.Menu.Main;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CoopLocal;

// "Options" page of the Local co-op menu (normal launch): replaces the Play / Options / Back entries by one entry
// per setting. Each press goes to the next value, saved at once in the settings file (see Settings).
public static class OptionsMenu
{
    private sealed class Row
    {
        public PawButton Button;
        public Func<string> Label;
        public Func<bool> Visible;
    }

    private const float MaxSteps = 4.3f; // height available, in normal steps between two entries

    private static readonly List<Row> Rows = new();
    private static readonly List<GameObject> Hidden = new(); // game buttons hidden while the page is shown
    private static UIMenuView _menu;
    private static VerticalLayoutGroup _layout;
    private static float _spacing; // the game's own spacing, restored when the page closes
    private static List<Screens.Info> _screens = new();

    public static bool Shown { get; private set; }

    private static string T(string fr, string en) => LocalMenu.T(fr, en);
    private static bool Several => _screens.Count >= 2;

    // The menu is rebuilt each time the player comes back to it: the entries are created again.
    public static void Build(UIMenuView menu)
    {
        _menu = menu;
        Shown = false;
        Rows.Clear();
        Hidden.Clear();
        _layout = menu._createLobbyButton.transform.parent.GetComponent<VerticalLayoutGroup>();
        if (_layout != null) _spacing = _layout.spacing;

        Add("Display", LayoutLabel, () => true, NextLayout);
        Add("SplitScreen", () => T("Sur : ", "On: ") + Name(Screens.SplitOn(_screens)),
            () => Several && Settings.Layout.Value == ScreenLayout.Split,
            () => Settings.SplitScreen.Value = Next(Screens.SplitOn(_screens)).Id);
        Add("Player1", () => T("Joueur 1 : ", "Player 1: ") + Name(Screens.DualOn(_screens).Item1),
            () => Several && Settings.Layout.Value == ScreenLayout.Dual, () => NextPlayerScreen(true));
        Add("Player2", () => T("Joueur 2 : ", "Player 2: ") + Name(Screens.DualOn(_screens).Item2),
            () => Several && Settings.Layout.Value == ScreenLayout.Dual, () => NextPlayerScreen(false));
        Add("Identify", () => T("Identifier les écrans", "Identify screens"), () => Several, () => ScreenNumbers.Show(_screens));
        Add("Taskbar", () => T("Barre des tâches en jeu : ", "Taskbar in game: ") + (Settings.CoverTaskbar.Value ? T("cachée", "hidden") : T("visible", "visible")),
            () => true, () => Settings.CoverTaskbar.Value = !Settings.CoverTaskbar.Value);
        Add("AutoStart", () => T("Démarrage auto : ", "Auto start: ") + (Settings.AutoStart.Value ? T("oui", "on") : T("non", "off")),
            () => true, () => Settings.AutoStart.Value = !Settings.AutoStart.Value);
        Add("Back", () => T("Retour", "Back"), () => true, Hide);
    }

    private static void Add(string name, Func<string> label, Func<bool> visible, Action click)
    {
        var button = LocalMenu.CloneButton(_menu._createLobbyButton, "CoopLocalOption" + name, () =>
        {
            click();
            if (Shown) Refresh();
        });
        button.transform.SetAsLastSibling();
        // Longer texts than in the game's menu: one smaller line, shrunk further if it does not fit.
        foreach (var text in button.GetComponentsInChildren<TMP_Text>(true))
        {
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.fontSizeMax = text.fontSize * 0.75f;
            text.fontSizeMin = text.fontSize * 0.4f;
            text.enableAutoSizing = true;
        }
        button.gameObject.SetActive(false);
        Rows.Add(new Row { Button = button, Label = label, Visible = visible });
    }

    public static void Show()
    {
        if (Shown || Rows.Count == 0) return;
        Shown = true;
        _notice = 0f;
        foreach (var b in new[] { _menu._createLobbyButton, _menu._findLobbyButton, _menu._coopBackButton })
        {
            if (b == null || !b.gameObject.activeSelf) continue;
            b.gameObject.SetActive(false);
            Hidden.Add(b.gameObject);
        }
        Refresh();
        Select(Rows[0].Button);
    }

    // Back to Play / Options / Back. Also called when the tab is left another way (Escape, B button).
    public static void Hide()
    {
        if (!Shown) return;
        Shown = false;
        ScreenNumbers.Close();
        if (_menu == null) return;
        foreach (var r in Rows) r.Button.gameObject.SetActive(false);
        foreach (var go in Hidden) go.SetActive(true);
        Hidden.Clear();
        if (_layout != null) _layout.spacing = _spacing;
        Select(_menu._findLobbyButton);
    }

    private static void Refresh()
    {
        _screens = Screens.All();
        int shown = 0;
        foreach (var r in Rows)
        {
            bool visible = r.Visible();
            r.Button.gameObject.SetActive(visible);
            if (!visible) continue;
            LocalMenu.SetLabel(r.Button.gameObject, r.Label());
            shown++;
        }
        // On a 16:9 screen, there is room for about 5 entries above the news banners: bring them closer beyond that.
        if (_layout == null) return;
        float step = Rows[0].Button.GetComponent<RectTransform>().rect.height + _spacing;
        _layout.spacing = _spacing - step * Math.Max(0f, 1f - MaxSteps / (shown - 1));
    }

    // Keeps the gamepad selection on a visible entry.
    private static void Select(PawButton button)
    {
        try { button.GetComponent<NavigationElement>()?.Select(); }
        catch (Exception e) { Plugin.Instance.Log.LogWarning("Options: selection: " + e.Message); }
    }

    // ---------------------------------------------------------------- settings

    private static float _notice;

    public static void Tick(float dt)
    {
        if (_notice <= 0f || (_notice -= dt) > 0f || !Shown) return;
        Refresh();
    }

    private static string LayoutLabel() => _notice > 0f ? T("Un seul écran branché", "Only one screen connected") : T("Affichage : ", "Display: ") + (!Several || Settings.Layout.Value == ScreenLayout.Split
        ? T("écran partagé", "split screen")
        : Settings.Layout.Value == ScreenLayout.Dual ? T("un écran chacun", "one screen each") : T("demander", "ask"));

    private static void NextLayout()
    {
        if (!Several)
        {
            _notice = 2.5f; // shown by the entry itself (LayoutLabel): a dialog would take the gamepad selection away
            return;
        }
        Settings.Layout.Value = Settings.Layout.Value switch
        {
            ScreenLayout.Ask => ScreenLayout.Split,
            ScreenLayout.Split => ScreenLayout.Dual,
            _ => ScreenLayout.Ask,
        };
    }

    // The two players cannot share a screen: taking the other player's screen swaps them.
    private static void NextPlayerScreen(bool first)
    {
        var (s1, s2) = Screens.DualOn(_screens);
        var mine = first ? s1 : s2;
        var other = first ? s2 : s1;
        var next = Next(mine);
        if (next == other) other = mine;
        Settings.Player1Screen.Value = (first ? next : other).Id;
        Settings.Player2Screen.Value = (first ? other : next).Id;
    }

    private static Screens.Info Next(Screens.Info s) => _screens[(_screens.IndexOf(s) + 1) % _screens.Count];

    private static string Name(Screens.Info s) => T("écran ", "screen ") + (_screens.IndexOf(s) + 1) + (s.Primary ? T(" (principal)", " (main)") : "");
}
