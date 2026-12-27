using System;

namespace CoopLocal;

// Decides which XInput slot (0 to 3) belongs to which player, and sticks to the controller.
// Neither the order of the connected controllers nor the slot number is enough:
//  - when a controller drops out (empty battery, idle, Bluetooth), the others would move up;
//  - Steam Input can put another controller into a slot while playing, without any disconnection.
// So each player keeps their controller, recognized by its id when there is one (see SteamPads):
//  - two controllers connected at the start: the first one is player 1's, the second one player 2's;
//  - one controller only: it is player 2's as soon as it is used (player 1 has the keyboard and mouse);
//  - a controller that moves to another slot, or comes back in another slot, stays with its player;
//  - without an id, the player keeps the slot while the controller is away;
//  - a player without a controller gets any free one as soon as it is used
//    (not before: an unused third controller must not take the place).
public sealed class ControllerSlots
{
    public const int Count = 4;
    public const int None = -1;

    private sealed class Seat
    {
        public int Slot = None;
        public ulong Id;        // 0 = unknown
        public bool HadOne;     // this player has already had a controller
        public void Take(int slot, ulong id) { Slot = slot; Id = id; HadOne = true; }
        public void Clear() { Slot = None; Id = 0; HadOne = false; }
    }

    private readonly Seat _p1 = new(), _p2 = new();

    public int Player1 => _p1.Slot;
    public int Player2 => _p2.Slot;

    public void Reset() { _p1.Clear(); _p2.Clear(); }

    // One entry per slot. ids: 0 = unknown. Returns true if a player's slot has changed.
    public bool Update(bool[] connected, bool[] inUse, ulong[] ids)
    {
        int before1 = Player1, before2 = Player2;
        if (!_p1.HadOne && !_p2.HadOne)
        {
            int first = Array.IndexOf(connected, true);
            int second = first >= 0 ? Array.IndexOf(connected, true, first + 1) : None;
            if (second >= 0) { _p1.Take(first, ids[first]); _p2.Take(second, ids[second]); }
            else if (first >= 0 && inUse[first]) _p2.Take(first, ids[first]);
        }
        else
        {
            Follow(connected, ids);
            for (int i = 0; i < Count; i++)
            {
                if (!connected[i] || !inUse[i] || i == Player1 || i == Player2) continue;
                // A player who lost a controller comes before a player who never had one.
                if (_p1.HadOne && IsAway(_p1, connected)) _p1.Take(i, ids[i]);
                else if (_p2.HadOne && IsAway(_p2, connected)) _p2.Take(i, ids[i]);
                else if (!_p1.HadOne) _p1.Take(i, ids[i]);
            }
        }
        return Player1 != before1 || Player2 != before2;
    }

    private static bool IsAway(Seat s, bool[] connected) => s.Slot == None || !connected[s.Slot];

    // Finds the slot where each player's controller is now.
    private void Follow(bool[] connected, ulong[] ids)
    {
        int exact1 = Find(_p1, connected, ids, None, exact: true);
        int exact2 = Find(_p2, connected, ids, None, exact: true);
        int slot1 = exact1 != None ? exact1 : Locate(_p1, connected, ids, exact2);
        int slot2 = exact2 != None ? exact2 : Locate(_p2, connected, ids, slot1);
        _p1.Slot = slot1;
        _p2.Slot = slot2 == slot1 ? None : slot2;
        Learn(_p1, connected, ids);
        Learn(_p2, connected, ids);
    }

    private static int Locate(Seat s, bool[] connected, ulong[] ids, int taken)
    {
        int same = Find(s, connected, ids, taken, exact: false);
        if (same != None) return same;
        if (s.Slot == None || s.Slot == taken) return None;
        // Not found: keep the slot, unless another controller is in it now.
        return connected[s.Slot] && s.Id != 0 && ids[s.Slot] != 0 ? None : s.Slot;
    }

    private static int Find(Seat s, bool[] connected, ulong[] ids, int taken, bool exact)
    {
        if (s.Id == 0) return None;
        bool Match(int i) => i != taken && connected[i] && ids[i] != 0 && (exact ? ids[i] == s.Id : SameDevice(ids[i], s.Id));
        if (s.Slot != None && Match(s.Slot)) return s.Slot;
        for (int i = 0; i < Count; i++) if (Match(i)) return i;
        return None;
    }

    // Steam changes the upper 16 bits when a controller is connected again; the rest is its serial number.
    private static bool SameDevice(ulong a, ulong b) => (a & 0xFFFFFFFFFFFF) == (b & 0xFFFFFFFFFFFF);

    private static void Learn(Seat s, bool[] connected, ulong[] ids)
    {
        if (s.Slot != None && connected[s.Slot] && ids[s.Slot] != 0) s.Id = ids[s.Slot];
    }
}
