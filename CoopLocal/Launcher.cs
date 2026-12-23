using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace CoopLocal;

// Opens the local co-op windows, from the game itself (there is no separate program):
//  1. normal launch: "Play" in the Local co-op menu reopens the game as window 1, then this process quits;
//  2. window 1 starts the controller relay (see Relay), then window 2 a few seconds later.
// Every process started here is the game's own executable, with the options described in Role.
public static class Launcher
{
    private const string WindowMutex = "Local\\PaoPaoCoopWindow"; // + 1 or 2: exists while that window is open
    private const float SecondWindowDelay = 5f;
    private const float QuitDelay = 1f;

    private static float _t;
    private static bool _quitting, _secondStarted;
    private static Mutex _windowMutex; // kept referenced for as long as the process lives

    private static BepInEx.Logging.ManualLogSource Log => Plugin.Instance.Log;

    // ---------------------------------------------------------------- normal launch

    public static void OnPlayClicked()
    {
        if (_quitting) return;
        if (AnyWindowOpen())
        {
            LocalMenu.ShowMessage(LocalMenu.T("La coop locale est déjà ouverte.", "Local co-op is already open."));
            return;
        }
        var screens = Screens.All();
        foreach (var s in screens)
            Log.LogInfo($"Screen {s.Id}{(s.Primary ? " (main)" : "")}: {s.Bounds.Right - s.Bounds.Left}x{s.Bounds.Bottom - s.Bounds.Top} at {s.Bounds.Left},{s.Bounds.Top}");

        bool dual = Settings.Layout.Value == ScreenLayout.Dual;
        string missing = Screens.Missing(screens);
        if (screens.Count >= 2 && Settings.Layout.Value == ScreenLayout.Ask) LocalMenu.AskLayout(Open);
        else if (missing != null) LocalMenu.AskMissingScreen(missing, () => Open(dual));
        else Open(dual);
    }

    private static void Open(bool dual)
    {
        if (_quitting) return;
        try
        {
            var rects = Screens.Rects(Screens.All(), dual, Settings.CoverTaskbar.Value);
            StartWindow(1, rects?[0], rects?[1]);
            _quitting = true;
            _t = 0f;
        }
        catch (Exception e)
        {
            Log.LogError("Launcher: " + e);
            LocalMenu.ShowMessage(LocalMenu.T("Impossible d'ouvrir la coop locale.\n\n", "Local co-op could not be opened.\n\n") + e.Message);
        }
    }

    // ---------------------------------------------------------------- every frame

    public static void Tick(float dt)
    {
        _t += dt;
        ScreenNumbers.Tick(dt);
        if (_quitting && _t > QuitDelay)
        {
            _t = float.MinValue; // only once
            Log.LogInfo("Launcher: window 1 started, closing this one");
            Application.Quit();
        }
        if (Role.Active && Role.IsFirstWindow && !_secondStarted && _t > SecondWindowDelay)
        {
            _secondStarted = true;
            try { StartWindow(2, Option("--coop-rect2"), null); }
            catch (Exception e) { Log.LogError("Launcher: window 2 could not be started: " + e); }
        }
    }

    // Called when a co-op window loads.
    public static void WindowOpened()
    {
        _windowMutex = new Mutex(false, WindowMutex + Role.Window);
        if (!Role.IsFirstWindow) return;
        try { StartGame("coop_relay.log", "--coop-relay", "-batchmode", "-nographics"); }
        catch (Exception e) { Log.LogError("Launcher: the controller relay could not be started: " + e); }
    }

    public static bool AnyWindowOpen() => IsOpen(1) || IsOpen(2);

    private static bool IsOpen(int window)
    {
        if (!Mutex.TryOpenExisting(WindowMutex + window, out var m)) return false;
        m.Dispose();
        return true;
    }

    // ---------------------------------------------------------------- processes

    // rect2: only for window 1, which passes it on to window 2.
    private static void StartWindow(int window, string rect, string rect2)
    {
        var args = Settings.AutoStart.Value
            ? new[] { window == 1 ? "--coop-host" : "--coop-join" }
            : new[] { "--coop-local", "--coop-window", window.ToString() };
        if (rect != null) args = args.Concat(new[] { "--coop-rect", rect }).ToArray();
        if (rect2 != null) args = args.Concat(new[] { "--coop-rect2", rect2 }).ToArray();
        StartGame($"coop_player{window}.log", args.Append("-popupwindow").ToArray());
    }

    private static void StartGame(string logName, params string[] args)
    {
        string logs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PaoPaoLocalCoop", "logs");
        Directory.CreateDirectory(logs);

        string exe = BepInEx.Paths.ExecutablePath;
        var psi = new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.ArgumentList.Add("-logFile");
        psi.ArgumentList.Add(Path.Combine(logs, logName));
        // The mod loader marks its process as "already initialized" with DOORSTOP_* variables. A game started from
        // here would inherit them and could then skip loading the mod.
        foreach (var key in psi.Environment.Keys.Where(k => k.StartsWith("DOORSTOP_", StringComparison.OrdinalIgnoreCase)).ToList())
            psi.Environment.Remove(key);

        using var p = Process.Start(psi);
        Log.LogInfo($"Launcher: started {Path.GetFileName(exe)} {string.Join(" ", args)} (pid {p?.Id})");
    }

    // Value following a launch option, or null.
    public static string Option(string name)
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
