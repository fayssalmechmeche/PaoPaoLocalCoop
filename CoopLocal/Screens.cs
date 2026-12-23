using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace CoopLocal;

// Connected screens, and the rectangle of each game window ("x,y,width,height", physical pixels).
public static class Screens
{
    public sealed class Info
    {
        public string Id; // e.g. DISPLAY2
        public bool Primary;
        public RECT Bounds, WorkArea;
    }

    // From left to right, then top to bottom.
    public static List<Info> All()
    {
        var list = new List<Info>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr _, ref RECT _, IntPtr _) =>
        {
            var mi = new MONITORINFOEX { Size = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfo(monitor, ref mi))
                list.Add(new Info { Id = mi.Device.Replace(@"\\.\", ""), Primary = (mi.Flags & 1) != 0, Bounds = mi.Monitor, WorkArea = mi.Work });
            return true;
        }, IntPtr.Zero);
        list.Sort((a, b) => a.Bounds.Left != b.Bounds.Left ? a.Bounds.Left.CompareTo(b.Bounds.Left) : a.Bounds.Top.CompareTo(b.Bounds.Top));
        return list;
    }

    // Rectangle of window 1 and window 2, or null if no screen was found (each window then places itself).
    public static string[] Rects(List<Info> screens, bool dual, bool coverTaskbar)
    {
        if (screens.Count == 0) return null;
        if (dual && screens.Count >= 2)
        {
            var (s1, s2) = DualOn(screens);
            // Whole screen, not the work area: above the taskbar the window is wider than the game's maximum
            // aspect ratio and the game adds black bars on the sides.
            return new[] { Text(s1.Bounds), Text(s2.Bounds) };
        }
        var one = SplitOn(screens);
        var r = coverTaskbar ? one.Bounds : one.WorkArea;
        int w = (r.Right - r.Left) / 2;
        return new[]
        {
            Text(new RECT { Left = r.Left, Top = r.Top, Right = r.Left + w, Bottom = r.Bottom }),
            Text(new RECT { Left = r.Left + w, Top = r.Top, Right = r.Left + 2 * w, Bottom = r.Bottom }),
        };
    }

    // Screen used by the split screen: the chosen one, or the main screen.
    public static Info SplitOn(List<Info> screens) => Find(screens, Settings.SplitScreen.Value) ?? Main(screens);

    // One screen per player (two screens or more): the chosen ones, otherwise the main screen and the first other one.
    public static (Info, Info) DualOn(List<Info> screens)
    {
        var s1 = Find(screens, Settings.Player1Screen.Value);
        var s2 = Find(screens, Settings.Player2Screen.Value);
        if (s1 == null) s1 = s2 != Main(screens) ? Main(screens) : screens.Find(s => s != s2);
        if (s2 == null || s2 == s1) s2 = screens.Find(s => s != s1);
        return (s1, s2);
    }

    // Chosen screens that are no longer connected ("DISPLAY2, DISPLAY3"), or null.
    public static string Missing(List<Info> screens)
    {
        var ids = Settings.Layout.Value switch
        {
            ScreenLayout.Split => new[] { Settings.SplitScreen.Value },
            ScreenLayout.Dual => new[] { Settings.Player1Screen.Value, Settings.Player2Screen.Value },
            _ => Array.Empty<string>(),
        };
        var missing = Array.FindAll(ids, id => !string.IsNullOrWhiteSpace(id) && Find(screens, id) == null);
        return missing.Length > 0 ? string.Join(", ", missing) : null;
    }

    private static Info Main(List<Info> screens) => screens.Find(s => s.Primary) ?? screens[0];

    private static Info Find(List<Info> screens, string id) =>
        string.IsNullOrWhiteSpace(id) ? null : screens.Find(s => string.Equals(s.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));

    private static string Text(RECT r) => $"{r.Left},{r.Top},{r.Right - r.Left},{r.Bottom - r.Top}";

    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int Size;
        public RECT Monitor, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr dc, ref RECT rect, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc cb, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX mi);
}
