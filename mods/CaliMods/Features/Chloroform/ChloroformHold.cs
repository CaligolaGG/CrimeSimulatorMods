using System.Collections.Generic;
using CaliMods.Core;
using HarmonyLib;
using UnityEngine;

namespace CaliMods.Features.Chloroform;

/// <summary>
/// Holding an NPC for a few seconds. NPC AI only runs on its state authority (the host): <c>NPC.Update</c>
/// does shared visuals first (UIController, Animator from networked bools, highlight), then returns on
/// non-authority clients, then runs the AI. While an NPC is held, a prefix replaces the whole Update on the
/// host with: the shared visuals + "stand still (RichAI canMove/maxSpeed), keep the police call timer at
/// zero, play the held animation", so the NPC can't see, hear, call or act. The hold ends by itself; the
/// knock-out is sent by the player who used the chloroform (<c>RPC_KnockDown</c> works from any client).
/// Requests from other players arrive through <see cref="ChloroformNet"/>.
/// </summary>
[HarmonyPatch]
internal static class ChloroformHold
{
    private sealed class Held { public float Until; public float SavedMaxSpeed; }

    private static readonly Dictionary<NPC, Held> HeldNpcs = new();

    /// <summary>Starts holding (host only: needs state authority over the NPC).</summary>
    internal static void StartHold(NPC npc, float seconds)
    {
        if (npc == null || !npc.HasStateAuthority || !npc.isReady)
            return;
        if (!HeldNpcs.TryGetValue(npc, out var held))
            HeldNpcs[npc] = held = new Held { SavedMaxSpeed = npc.AI != null ? npc.AI.maxSpeed : 0f };
        held.Until = Time.time + seconds;
        npc.sawPlayerBeforeKnockdown = false; // grabbed from behind: they don't know who did it
        StopCalls(npc);
        Plugin.Log.LogInfo($"Chloroform: holding '{npc.name}' for {seconds:0.#} s.");
    }

    internal static bool IsHeld(NPC npc) => npc != null && HeldNpcs.ContainsKey(npc);

    [HarmonyPrefix, HarmonyPatch(typeof(NPC), "Update")]
    private static bool BeforeNpcUpdate(NPC __instance)
    {
        if (HeldNpcs.Count == 0 || !HeldNpcs.TryGetValue(__instance, out var held))
            return true;
        if (Time.time >= held.Until || !__instance.HasStateAuthority || !__instance.isReady || IsDown(__instance))
        {
            Release(__instance, held);
            return true;
        }
        PatchGuard.Run("Chloroform (hold)", () => HoldFrame(__instance));
        return false;
    }

    private static void HoldFrame(NPC npc)
    {
        npc.UIController();
        npc.Animator();
        if (npc.AI != null)
        {
            npc.AI.canMove = false;
            npc.AI.maxSpeed = 0f;
        }
        StopCalls(npc);
        npc.lookAtHeadWeight = 0f;
        npc.sawPlayerBeforeKnockdown = false;
        npc.AllAnimatorFalse();
        switch (ChloroformSettings.HeldAnimation)
        {
            case "Surprised": npc.animatorSurprised = true; break;
            case "Tazed": npc.animatorTazed = true; break;
            case "Kneel": npc.animatorKneel = true; break;
            default: npc.animatorScared = true; break;
        }
    }

    private static void StopCalls(NPC npc)
    {
        npc.callingCops = false;
        npc.calledCops = false;
        npc.callingCopsTimer = 0f;
        npc.disturbance = 0f;
    }

    private static void Release(NPC npc, Held held)
    {
        HeldNpcs.Remove(npc);
        if (npc == null) return;
        try
        {
            if (npc.AI != null && npc.AI.maxSpeed <= 0f) npc.AI.maxSpeed = held.SavedMaxSpeed;
            if (!IsDown(npc)) npc.AllAnimatorFalse();
        }
        catch { }
    }

    private static bool IsDown(NPC npc)
    {
        try { return npc.knockedDown || npc.isTiedUp || npc.health <= 0f; }
        catch { return true; }
    }
}
