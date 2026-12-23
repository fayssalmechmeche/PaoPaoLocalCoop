using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace CoopLocal;

// "Identify screens": shows each screen's number on it for a few seconds, in a plain Windows label.
public static class ScreenNumbers
{
    private const float Duration = 2.5f;

    private static readonly List<IntPtr> Windows = new();
    private static readonly List<IntPtr> Fonts = new();
    private static float _left;

    public static void Show(List<Screens.Info> screens)
    {
        Close();
        for (int i = 0; i < screens.Count; i++)
        {
            var b = screens[i].Bounds;
            int w = b.Right - b.Left, h = b.Bottom - b.Top, size = Math.Min(w, h) / 3;
            var hwnd = CreateWindowExW(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, "STATIC", (i + 1).ToString(),
                WS_POPUP | WS_VISIBLE | WS_BORDER | SS_CENTER | SS_CENTERIMAGE,
                b.Left + (w - size) / 2, b.Top + (h - size) / 2, size, size, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (hwnd == IntPtr.Zero) continue;
            var font = CreateFontW(-size * 3 / 4, 0, 0, 0, 700, 0, 0, 0, 1, 0, 0, 4, 0, "Segoe UI");
            SendMessageW(hwnd, WM_SETFONT, font, (IntPtr)1);
            Windows.Add(hwnd);
            Fonts.Add(font);
        }
        _left = Duration;
    }

    public static void Tick(float dt)
    {
        if (Windows.Count > 0 && (_left -= dt) <= 0f) Close();
    }

    public static void Close()
    {
        foreach (var w in Windows) DestroyWindow(w);
        foreach (var f in Fonts) DeleteObject(f);
        Windows.Clear();
        Fonts.Clear();
    }

    private const uint WS_POPUP = 0x80000000, WS_VISIBLE = 0x10000000, WS_BORDER = 0x00800000, SS_CENTER = 0x1, SS_CENTERIMAGE = 0x200;
    private const uint WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000, WM_SETFONT = 0x30;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(uint exStyle, string cls, string text, uint style, int x, int y, int w, int h,
                                                 IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr SendMessageW(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline,
                                             uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, string face);
}
