using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CoopLocal;

// The host's character inside a world.
// A world stores one state per player (inventory, quests, position...) under the player's account id. Before 0.4.0 the
// host was connected with the developers' test tool id, "0000", instead of the account used in solo: a world played in
// solo looked empty in local co-op, and co-op progress was missing in solo. The host now uses the account.
// This class moves the progress saved under "0000" to the account: both ids are swapped in the world file, before the
// game loads it. Nothing is deleted, and the original file is copied to the backup folder first.
public static class HostCharacter
{
    public const string OldId = "0000";
    public enum Status { Nothing, MoveOld, Ask }

    // MoveOld: only the old co-op character has progress. Ask: the solo character has some too, the player must choose.
    public static Status Check(string world, string accountId)
    {
        if (string.IsNullOrEmpty(accountId) || accountId == OldId || !HasProgress(world, OldId)) return Status.Nothing;
        return HasProgress(world, accountId) ? Status.Ask : Status.MoveOld;
    }

    // "Players": [ { "UserId": "...", ..., "PlayerState": null or { ... } }, ... ]
    private static bool HasProgress(string world, string id)
    {
        var user = Regex.Match(world, "\"UserId\"\\s*:\\s*\"" + Regex.Escape(id) + "\"");
        if (!user.Success) return false;
        var state = new Regex("\"PlayerState\"\\s*:\\s*(null|\\{)").Match(world, user.Index);
        if (!state.Success || state.Groups[1].Value == "null") return false;
        int next = world.IndexOf("\"UserId\"", user.Index + user.Length, StringComparison.Ordinal);
        return next < 0 || next > state.Index; // the state must belong to this player
    }

    // Exchanges the two ids everywhere (player list, mail already received...).
    public static string Swap(string world, string accountId)
    {
        string old = "\"" + OldId + "\"", account = "\"" + accountId + "\"";
        var parts = world.Split(new[] { old }, StringSplitOptions.None);
        for (int i = 0; i < parts.Length; i++) parts[i] = parts[i].Replace(account, old);
        return string.Join(account, parts);
    }

    // Latin1: every byte is kept as it is.
    public static string Read(string file) => File.Exists(file) ? File.ReadAllText(file, Encoding.Latin1) : "";

    // Returns the path of the copy of the original file. Throws, without touching the world, if that copy cannot be made.
    public static string SwapFile(string file, string accountId, string backupFolder)
    {
        string world = Read(file);
        Directory.CreateDirectory(backupFolder);
        string backup = Path.Combine(backupFolder, $"{Path.GetFileNameWithoutExtension(file)}_{DateTime.Now:yyyyMMdd_HHmmss}.data");
        File.Copy(file, backup, true);
        string temp = Path.Combine(backupFolder, "world.tmp");
        File.WriteAllText(temp, Swap(world, accountId), Encoding.Latin1);
        File.Copy(temp, file, true);
        File.Delete(temp);
        return backup;
    }
}
