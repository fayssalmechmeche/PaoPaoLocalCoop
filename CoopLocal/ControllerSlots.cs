using System;

namespace CoopLocal;

// Decides which XInput slot (0 to 3) belongs to which player, and sticks to it.
// The slots must not be recomputed from the list of connected controllers ("1st one = window 1, 2nd one = window 2"):
// as soon as a controller drops out (empty battery, idle, Bluetooth), the others move up and a player
// suddenly drives the other player's window. So:
//  - two controllers connected at the start: the first one is player 1's, the second one player 2's;
//  - one controller only: it is player 2's as soon as it is used (player 1 has the keyboard and mouse);
//  - a player whose controller drops out keeps the slot: nobody else is affected, and the controller works again
//    when it comes back;
//  - if it comes back in another slot, it is given to the player who misses one as soon as it is used
//    (not before: an unused third controller must not take the place).
public sealed class ControllerSlots
{
    public const int Count = 4;
    public const int None = -1;

    public int Player1 { get; private set; } = None;
    public int Player2 { get; private set; } = None;

    public void Reset() => Player1 = Player2 = None;

    // connected / inUse: one entry per slot. Returns true if a player's slot has changed.
    public bool Update(bool[] connected, bool[] inUse)
    {
        int before1 = Player1, before2 = Player2;
        if (Player1 == None && Player2 == None)
        {
            int first = Array.IndexOf(connected, true);
            int second = first >= 0 ? Array.IndexOf(connected, true, first + 1) : None;
            if (second >= 0) { Player1 = first; Player2 = second; }
            else if (first >= 0 && inUse[first]) Player2 = first;
        }
        else
        {
            for (int i = 0; i < Count; i++)
            {
                if (!connected[i] || !inUse[i] || i == Player1 || i == Player2) continue;
                // A player who lost a controller comes before a player who never had one.
                if (IsLost(Player1, connected)) Player1 = i;
                else if (IsLost(Player2, connected)) Player2 = i;
                else if (Player1 == None) Player1 = i;
            }
        }
        return Player1 != before1 || Player2 != before2;
    }

    private static bool IsLost(int slot, bool[] connected) => slot != None && !connected[slot];
}
