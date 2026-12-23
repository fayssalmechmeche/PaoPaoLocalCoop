using BepInEx.Configuration;

namespace CoopLocal;

public enum ScreenLayout { Ask, Split, Dual }

// Settings, in BepInEx/config/local.paopao.cooplocal.cfg (created on first launch).
public static class Settings
{
    public static ConfigEntry<ScreenLayout> Layout;
    public static ConfigEntry<string> SplitScreen, Player1Screen, Player2Screen;
    public static ConfigEntry<bool> CoverTaskbar, AutoStart;
    private static ConfigEntry<string> _characterChosen;

    public static void Load(ConfigFile c)
    {
        Layout = c.Bind("Screens", "Layout", ScreenLayout.Ask,
            "Ask: with two screens or more, ask each time.\nSplit: both windows side by side on one screen.\nDual: one screen per player.");
        SplitScreen = c.Bind("Screens", "SplitScreen", "", "Screen used by the split screen, e.g. DISPLAY1. Empty = main screen.");
        Player1Screen = c.Bind("Screens", "Player1Screen", "", "One screen per player: screen of window 1, e.g. DISPLAY1. Empty = main screen.");
        Player2Screen = c.Bind("Screens", "Player2Screen", "", "One screen per player: screen of window 2, e.g. DISPLAY2. Empty = first other screen.");
        CoverTaskbar = c.Bind("Screens", "CoverTaskbar", false,
            "true: the taskbar is hidden while the game is in front, and the game windows use the whole screen.\nfalse: in split screen, they stop above the taskbar.");
        AutoStart = c.Bind("Start", "AutoStart", false,
            "true: skip the menus. Window 1 hosts the last played world and window 2 joins it.");
        _characterChosen = c.Bind("Worlds", "CharacterChosen", "",
            "Worlds for which you already chose between your solo character and the one from an older version of local co-op.\nEmpty this line to be asked again.");
    }

    public static bool IsCharacterChosen(string worldId) => _characterChosen.Value.Contains(worldId);

    public static void SetCharacterChosen(string worldId)
    {
        if (!IsCharacterChosen(worldId)) _characterChosen.Value = (_characterChosen.Value + " " + worldId).Trim();
    }
}
