using HarmonyLib;
using UnityEngine;

namespace CaliMods.Core;

/// <summary>
/// Custom items lying in the world (grappling hook, chloroform...) are an existing item's pickup with the
/// base item's renderers turned off and our model (a child named "CaliMods_...") added. Throwable base items
/// (the Axe, the usual base) have a "thrown" visual: on every collision <c>Pickupable.OnCollisionEnter</c> calls
/// <c>RPC_ActivateThrown(false)</c>, which sets <c>renderer.enabled = true</c> on the base mesh, so the axe showed
/// up again as soon as a delivered/dropped item hit the ground. This hides it again after every such call
/// (and from the custom-item scans as a fallback).
/// </summary>
[HarmonyPatch]
internal static class BaseModelHider
{
    internal const string ModelPrefix = "CaliMods_";

    /// <summary>True if the pickup carries one of our models.</summary>
    internal static bool HasCustomModel(Pickupable p)
    {
        if (p == null)
            return false;
        foreach (Transform child in p.transform)
            if (child.name.StartsWith(ModelPrefix))
                return true;
        return false;
    }

    /// <summary>Turns off every renderer of the pickup that isn't part of one of our models.</summary>
    internal static void HideBase(Pickupable p)
    {
        if (p == null)
            return;
        foreach (var r in p.GetComponentsInChildren<Renderer>(true))
        {
            if (r.enabled && !IsOurs(r.transform, p.transform))
                r.enabled = false;
        }
    }

    private static bool IsOurs(Transform start, Transform root)
    {
        for (var t = start; t != null && t != root; t = t.parent)
            if (t.name.StartsWith(ModelPrefix))
                return true;
        return false;
    }

    /// <summary>Re-hides the base model of a decorated pickup if it's visible again.</summary>
    internal static void Rehide(Pickupable p)
    {
        if (HasCustomModel(p))
            HideBase(p);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Pickupable), nameof(Pickupable.RPC_ActivateThrown))]
    private static void AfterActivateThrown(Pickupable __instance) =>
        PatchGuard.Run("Custom item model", () => Rehide(__instance));
}
