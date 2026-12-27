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
// It also decides which slot belongs to which player (ControllerSlots), so that both windows always agree.
// It runs before the game has loaded anything and never goes further: it stops when both windows are closed.
public static class Relay
{
    public const string MapName = "Local\\PaoPaoCoopXInput";
    public const int SlotSize = 20; // code(4) packet(4) buttons(2) LT(1) RT(1) LX LY RX RY (4x2)
    // After the 4 slots: slot of player 1 (4) and of player 2 (4), as slot + 1. 0 = no controller (also before the first write).
    public const int PlayersOffset = ControllerSlots.Count * SlotSize;
    private const int MapSize = PlayersOffset + 2 * 4;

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
                using var map = MemoryMappedFile.CreateOrOpen(MapName, MapSize);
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
        var players = new ControllerSlots();
        var connected = new bool[ControllerSlots.Count];
        var inUse = new bool[ControllerSlots.Count];
        var ids = new ulong[ControllerSlots.Count];
        var sinceIds = Stopwatch.StartNew();
        string lastSummary = null;
        while (true)
        {
            bool changed = false;
            for (uint i = 0; i < ControllerSlots.Count; i++)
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
                changed |= connected[i] != (code == 0);
                connected[i] = code == 0;
                inUse[i] = code == 0 && st.InUse;
            }
            // Which controller is in which slot can change at any time with Steam Input.
            if (changed || sinceIds.ElapsedMilliseconds >= 20)
            {
                sinceIds.Restart();
                SteamPads.Read(connected, ids);
                changed = true; // only logged if the text is different
            }
            changed |= players.Update(connected, inUse, ids);
            view.Write(PlayersOffset + 0, players.Player1 + 1);
            view.Write(PlayersOffset + 4, players.Player2 + 1);
            if (changed) LogPlayers(players, connected, ref lastSummary);
            if (Settings.CoverTaskbar.Value && taskbar.ElapsedMilliseconds > 250)
            {
                taskbar.Restart();
                Taskbar.Update();
            }
            if (check.ElapsedMilliseconds > 1000)
            {
                check.Restart();
                if (Launcher.AnyWindowOpen()) lastSeen.Restart();
                else
                {
                    players.Reset(); // windows reopened before this process stops: start again from the connected controllers
                    if (lastSeen.ElapsedMilliseconds > 5000) return;
                }
            }
            Thread.Sleep(2);
        }
    }

    // With the time: the only trace of a controller that dropped out or changed slots while playing.
    private static void LogPlayers(ControllerSlots players, bool[] connected, ref string last)
    {
        string Text(int slot) => slot == ControllerSlots.None ? "none" : $"#{slot}{(connected[slot] ? "" : " (disconnected)")}";
        string all = "";
        for (int i = 0; i < connected.Length; i++) if (connected[i]) all += $" #{i}{(SteamPads.Types[i] == null ? "" : $" ({SteamPads.Types[i]})")}";
        string summary = $"player 1 = {Text(players.Player1)}, player 2 = {Text(players.Player2)}, connected:{(all == "" ? " none" : all)}";
        if (summary == last) return;
        last = summary;
        Plugin.Instance.Log.LogInfo($"Relay [{DateTime.Now:HH:mm:ss}]: {summary}");
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct XInputState
    {
        public uint PacketNumber;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short ThumbLX, ThumbLY, ThumbRX, ThumbRY;

        // A button is pressed, or a trigger or stick is clearly moved.
        public readonly bool InUse => Buttons != 0 || LeftTrigger > 60 || RightTrigger > 60 ||
            Moved(ThumbLX) || Moved(ThumbLY) || Moved(ThumbRX) || Moved(ThumbRY);
        private static bool Moved(short v) => Math.Abs((int)v) > 12000; // ~0.37: above stick noise
    }

    [DllImport("xinput1_4.dll")] public static extern uint XInputGetState(uint userIndex, out XInputState state);
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint ms);
}
