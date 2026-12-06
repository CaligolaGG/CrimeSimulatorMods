using System;
using CaliMods.Core;

namespace CaliMods.Features.Cheats;

/// <summary>
/// "Cheat menu" page of the Custom Mods window. Uses the game's own networked calls, so the result is
/// synced in co-op like normal rewards:
/// credits = <c>WorldManager.RPC_AddMoney</c> (runs on the host, shared credits);
/// quota money = <c>QuotaManager.RPC_AddValue</c>;
/// XP = <c>WorldManager.RPC_AddXP</c> (every player receives it, like job XP).
/// </summary>
internal static class CheatMenu
{
    internal static void Register()
    {
        ImmortalCheat.Register();
        CheatRegistry.Register("Add credits", "Adds to the shared credits used in the computer.",
            amount => Run(wm => wm.RPC_AddMoney(amount), $"Added {amount} credits."));
        CheatRegistry.Register("Add quota money", "Adds to the current quota ($).",
            amount => Run(wm => wm.quotaManager.RPC_AddValue(amount), $"Added ${amount} to the quota."));
        CheatRegistry.Register("Add XP", "Adds experience (every player in the session gets it, like job XP).",
            amount => Run(wm => wm.RPC_AddXP(amount), $"Added {amount} XP."));
        LeafletSpawner.Register();
    }

    private static string Run(Action<WorldManager> action, string done)
    {
        var wm = WorldManager.Instance;
        if (wm == null || wm.localPlayer == null)
            return "Only available during a game.";
        action(wm);
        Plugin.Log.LogInfo($"Cheat menu: {done}");
        return done;
    }
}
