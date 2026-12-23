using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace CoopLocal;

// CoverTaskbar setting: hides the taskbar while a game window is in front, so that it does not cover the bottom of
// the windows (Windows 11 keeps it above them, even "always on top" ones). No Windows setting is changed.
// Run by the relay, which outlives both windows. The taskbar comes back as soon as another program is in front, or
// when the game closes. If the relay is killed while it is hidden, a marker file makes the next launch show it again.
public static class Taskbar
{
    private static readonly string Marker = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PaoPaoLocalCoop", "taskbar_hidden.txt");
    private static readonly string[] Classes = { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" };
    private static bool _hidden;

    // Called several times per second. Windows may show the taskbar again by itself: it is hidden again.
    public static void Update()
    {
        var front = GetForegroundWindow();
        if (front == IntPtr.Zero) return; // focus is changing
        if (GameWindow(front))
        {
            if (!_hidden) File.WriteAllText(Marker, "The taskbar is hidden by the PAO PAO Local Co-op mod while the game is in front.");
            _hidden = true;
            ShowAll(SW_HIDE);
        }
        else Restore();
    }

    public static void Restore()
    {
        if (!_hidden) return;
        _hidden = false;
        ShowAll(SW_SHOW);
        File.Delete(Marker);
    }

    // On a normal launch: undoes a relay that was killed while the taskbar was hidden.
    public static void RestoreIfLeftHidden()
    {
        try
        {
            if (!File.Exists(Marker) || Launcher.AnyWindowOpen()) return;
            _hidden = true;
            Restore();
        }
        catch (Exception e) { Plugin.Instance.Log.LogWarning("Taskbar: " + e.Message); }
    }

    private static bool GameWindow(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        try
        {
            using var p = Process.GetProcessById((int)pid);
            using var me = Process.GetCurrentProcess();
            return p.ProcessName == me.ProcessName;
        }
        catch { return false; } // the process just ended
    }

    private static void ShowAll(int cmd)
    {
        foreach (var cls in Classes)
        {
            var w = IntPtr.Zero;
            while ((w = FindWindowEx(IntPtr.Zero, w, cls, null)) != IntPtr.Zero)
                if (IsWindowVisible(w) != (cmd == SW_SHOW)) ShowWindow(w, cmd);
        }
    }

    private const int SW_HIDE = 0, SW_SHOW = 5;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindWindowExW")]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
}
