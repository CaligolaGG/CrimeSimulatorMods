using CaliMods.Core;
using HarmonyLib;

namespace CaliMods.Features.Cheats;

/// <summary>
/// "Immortal" cheat (Cheat menu toggle, off at every game start, not saved). Applies to the LOCAL player of
/// each client that has it on: the game routes damage (<c>RPC_DealDamage</c>), the taser (<c>RPC_Tazed</c>) and
/// the out-of-map kill to the victim's own client (RpcTargets.StateAuthority), so every player with the mod
/// decides for themselves, host or guest:
/// <list type="bullet">
/// <item>no health loss: <c>FPP_Player.DealDamageToPlayer</c> (every damage source, incl. <c>RPC_DealDamage</c>
/// from NPCs, falls, the out-of-map 999) and armor damage (<c>RPC_DealDamageToArmor</c>) are skipped;</item>
/// <item>no death: <c>PlayerDeath</c> (health at max, sleepiness at 100, taser at low health) is skipped and
/// health/sleepiness are reset; sleep gas (<c>DealSleepiness</c>) does nothing;</item>
/// <item>free to leave the map: <c>KillOutOfMap.Trigger</c> (OutOfMapTrigger volume: voice line, then a kill
/// 4.5 s later in <c>KillPlayer</c>) is skipped, and a pending kill is cancelled.</item>
/// </list>
/// Each patch checks the instance is <c>WorldManager.localPlayer</c>: the RPC methods also run on the
/// caller's side (e.g. the host's NPCs damaging a guest), which must keep working for other players.
/// </summary>
[HarmonyPatch]
internal static class ImmortalCheat
{
    internal static bool Enabled;

    internal static void Register()
    {
        CheatRegistry.RegisterToggle("Immortal",
            "You take no damage and can't die, and leaving the map no longer triggers the warning and the kill. " +
            "Applies to whoever turns it on in their own game: each player with the mod can switch it on " +
            "for themselves (the host doesn't need it on). Turns off when you restart the game.",
            () => Enabled,
            on =>
            {
                Enabled = on;
                Plugin.Log.LogInfo($"Cheat menu: Immortal {(on ? "ON" : "OFF")}");
                if (on) Heal();
            });
    }

    private static bool AppliesTo(FPP_Player p)
    {
        if (!Enabled || p == null)
            return false;
        var wm = WorldManager.Instance;
        return wm != null && p == wm.localPlayer;
    }

    private static void Heal()
    {
        var p = WorldManager.Instance != null ? WorldManager.Instance.localPlayer : null;
        if (p == null)
            return;
        p.damage = 0f;
        p.sleepiness = 0f;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(FPP_Player), nameof(FPP_Player.DealDamageToPlayer))]
    private static bool BeforeDealDamage(FPP_Player __instance) => !AppliesTo(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(FPP_Player), nameof(FPP_Player.RPC_DealDamageToArmor))]
    private static bool BeforeArmorDamage(FPP_Player __instance) => !AppliesTo(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(FPP_Player), nameof(FPP_Player.DealSleepiness))]
    private static bool BeforeSleepiness(FPP_Player __instance) => !AppliesTo(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(FPP_Player), nameof(FPP_Player.PlayerDeath))]
    private static bool BeforeDeath(FPP_Player __instance)
    {
        if (!AppliesTo(__instance))
            return true;
        // Clear what triggered it, or PlayerHealth would call PlayerDeath again every frame.
        __instance.damage = 0f;
        __instance.sleepiness = 0f;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(KillOutOfMap), nameof(KillOutOfMap.Trigger))]
    private static bool BeforeOutOfMapTrigger() => !Enabled;

    [HarmonyPrefix, HarmonyPatch(typeof(KillOutOfMap), nameof(KillOutOfMap.KillPlayer))]
    private static bool BeforeOutOfMapKill(KillOutOfMap __instance)
    {
        if (!Enabled)
            return true;
        __instance.triggered = false; // cancel a kill that was already counting down
        __instance.killTimer = 0f;
        return false;
    }
}
