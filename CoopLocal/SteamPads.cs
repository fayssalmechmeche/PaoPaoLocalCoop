using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace CoopLocal;

// Tells which physical controller is behind each XInput slot, when Steam Input provides it.
// With Steam Input (always used for PlayStation and Switch controllers), the XInput slots are virtual, and Steam can
// put another controller into a slot while the game runs. XInput itself says nothing about it: state, packet
// numbers and connection look normal. Same method as SDL (SDL_xinputjoystick.c, SDL_steam_virtual_gamepad.c):
//  1. XInputGetCapabilitiesEx (not documented, exported by number) gives the Steam slot behind the XInput slot;
//  2. Steam's virtualgamepadinfo.txt gives the controller in that Steam slot.
// Without Steam Input (Xbox controllers read by Windows), the ids stay 0 = unknown.
public static unsafe class SteamPads
{
    private const uint FileCheckMs = 250;
    private const ushort SteamVendor = 0x28DE, SteamVirtualGamepad = 0x11FF;

    private static readonly Dictionary<uint, (ulong Handle, string Type)> _table = new();
    private static readonly Stopwatch _sinceCheck = new();
    private static string _path;
    private static DateTime _fileTime;
    private static bool _disabled;

    public static readonly string[] Types = new string[ControllerSlots.Count]; // "ps5", "ps4"...: for the log

    public static void Read(bool[] connected, ulong[] ids)
    {
        for (uint i = 0; i < ids.Length; i++)
        {
            ids[i] = 0;
            Types[i] = null;
            if (_disabled || !connected[i]) continue;
            try
            {
                if (!SteamSlot(i, out uint steamSlot)) continue;
                LoadTable();
                if (!_table.TryGetValue(steamSlot, out var pad)) continue;
                ids[i] = pad.Handle;
                Types[i] = pad.Type;
            }
            catch (Exception e)
            {
                _disabled = true;
                Plugin.Instance.Log.LogWarning("Relay: the controllers cannot be recognized: " + e.Message);
            }
        }
    }

    // XINPUT_CAPABILITIES (20 bytes), vendor (2), product (2), version (2), unknown (2), Steam slot (4).
    private static bool SteamSlot(uint xinputSlot, out uint steamSlot)
    {
        byte* caps = stackalloc byte[64];
        new Span<byte>(caps, 64).Clear();
        steamSlot = 0;
        if (XInputGetCapabilitiesEx(1, xinputSlot, 0, caps) != 0) return false;
        if (*(ushort*)(caps + 20) != SteamVendor || *(ushort*)(caps + 22) != SteamVirtualGamepad) return false;
        steamSlot = *(uint*)(caps + 28);
        return true;
    }

    private static void LoadTable()
    {
        if (_sinceCheck.IsRunning && _sinceCheck.ElapsedMilliseconds < FileCheckMs) return;
        _sinceCheck.Restart();
        _path ??= FindFile();
        if (_path == null) return;
        try
        {
            var time = File.GetLastWriteTimeUtc(_path);
            if (time == _fileTime) return;
            using var file = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var table = Parse(new StreamReader(file).ReadToEnd());
            if (table.Count == 0) return; // being written: keep the previous table, read it again next time
            _table.Clear();
            foreach (var p in table) _table[p.Key] = p.Value;
            _fileTime = time;
        }
        catch (IOException) { } // being written: same
    }

    // Steam gives the path to the games it starts; otherwise it is found from its overlay, loaded in this process.
    private static string FindFile()
    {
        string path = Environment.GetEnvironmentVariable("SteamVirtualGamepadInfo");
        if (!string.IsNullOrEmpty(path) && File.Exists(path)) return path;
        using var me = Process.GetCurrentProcess();
        foreach (ProcessModule m in me.Modules)
            if (string.Equals(m.ModuleName, "gameoverlayrenderer64.dll", StringComparison.OrdinalIgnoreCase))
            {
                path = Path.Combine(Path.GetDirectoryName(m.FileName), "config", "virtualgamepadinfo.txt");
                if (File.Exists(path)) return path;
            }
        return null;
    }

    // [slot 0] / name=... / VID=0x054c / PID=0x0ce6 / handle=0x... / type=ps5
    public static Dictionary<uint, (ulong Handle, string Type)> Parse(string text)
    {
        var table = new Dictionary<uint, (ulong Handle, string Type)>();
        bool inSlot = false;
        uint slot = 0;
        foreach (var raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith("[", StringComparison.Ordinal))
                inSlot = line.StartsWith("[slot ", StringComparison.Ordinal) && uint.TryParse(line.Substring(6).TrimEnd(']'), out slot);
            else if (inSlot && line.StartsWith("handle=0x", StringComparison.Ordinal)
                     && ulong.TryParse(line.Substring(9), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong handle))
                table[slot] = (handle, table.TryGetValue(slot, out var a) ? a.Type : null);
            else if (inSlot && line.StartsWith("type=", StringComparison.Ordinal))
                table[slot] = (table.TryGetValue(slot, out var b) ? b.Handle : 0, line.Substring(5));
        }
        return table;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "#108")]
    private static extern uint XInputGetCapabilitiesEx(uint reserved, uint userIndex, uint flags, byte* capabilities);
}
