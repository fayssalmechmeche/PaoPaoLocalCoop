using System;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Threading;

namespace CoopLocal;

// Controller relay (--coop-relay).
// Windows stops giving controller input to a program whose window is not in the foreground, so one of the two
// game windows would always be deaf. This process has no window (-batchmode -nographics), so it is not affected:
// it reads the 4 XInput slots and publishes their state in shared memory, which both windows read (XInputFeed).
// It runs before the game has loaded anything and never goes further: it stops when both windows are closed.
public static class Relay
{
    public const string MapName = "Local\\PaoPaoCoopXInput";
    public const int SlotSize = 20; // code(4) packet(4) buttons(2) LT(1) RT(1) LX LY RX RY (4x2)

    public static void Run()
    {
        var log = Plugin.Instance.Log;
        try
        {
            using var single = new Mutex(true, "Local\\PaoPaoCoopXInputRelay", out bool first);
            if (first)
            {
                log.LogInfo("Relay: reading the controllers");
                timeBeginPeriod(1); // Sleep(2) really lasts ~2 ms (otherwise ~15 ms)
                using var map = MemoryMappedFile.CreateOrOpen(MapName, 4 * SlotSize);
                using var view = map.CreateViewAccessor();
                try { Loop(view); }
                finally { Taskbar.Restore(); }
                log.LogInfo("Relay: both windows are closed, stopping");
            }
            else log.LogInfo("Relay: already running, stopping");
        }
        catch (Exception e) { log.LogError("Relay: " + e); }
        // Ends this process only. The game has not started in it: nothing to save or to close.
        Process.GetCurrentProcess().Kill();
    }

    private static void Loop(MemoryMappedViewAccessor view)
    {
        var check = Stopwatch.StartNew();
        var taskbar = Stopwatch.StartNew();
        var lastSeen = Stopwatch.StartNew();
        while (true)
        {
            for (uint i = 0; i < 4; i++)
            {
                uint code = XInputGetState(i, out var st);
                long o = i * SlotSize;
                view.Write(o + 0, code);
                view.Write(o + 4, st.PacketNumber);
                view.Write(o + 8, st.Buttons);
                view.Write(o + 10, st.LeftTrigger);
                view.Write(o + 11, st.RightTrigger);
                view.Write(o + 12, st.ThumbLX);
                view.Write(o + 14, st.ThumbLY);
                view.Write(o + 16, st.ThumbRX);
                view.Write(o + 18, st.ThumbRY);
            }
            if (Settings.CoverTaskbar.Value && taskbar.ElapsedMilliseconds > 250)
            {
                taskbar.Restart();
                Taskbar.Update();
            }
            if (check.ElapsedMilliseconds > 1000)
            {
                check.Restart();
                if (Launcher.AnyWindowOpen()) lastSeen.Restart();
                else if (lastSeen.ElapsedMilliseconds > 5000) return;
            }
            Thread.Sleep(2);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct XInputState
    {
        public uint PacketNumber;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short ThumbLX, ThumbLY, ThumbRX, ThumbRY;
    }

    [DllImport("xinput1_4.dll")] public static extern uint XInputGetState(uint userIndex, out XInputState state);
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
}
