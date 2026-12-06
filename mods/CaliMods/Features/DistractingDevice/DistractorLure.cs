using System.Collections.Generic;
using System.Linq;
using CaliMods.Core;
using Fusion;
using HarmonyLib;
using UnityEngine;

namespace CaliMods.Features.DistractingDevice;

/// <summary>
/// What a beep does on each client: plays the sound at the device, and sends the NPCs this client has state
/// authority over (NPC AI only runs there, i.e. the host) to check it out.
/// <para>Luring uses the game's own "check out the area" state (<c>NPC.CheckOutArea(pos)</c>: walk to the
/// nearest walkable point, look around 2.5 s, then <c>SetNewBehaviour</c> = back to the routine when
/// <c>currentAnger &lt;= 75</c>). It adds no anger/disturbance, so no alert meter, no "heard you" voice and no
/// police call: the NPC just walks over. Hearing/seeing the player on the way works as usual.</para>
/// <para>An <c>NPC.Update</c> postfix watches lured NPCs: once one is within reach of the device it looks for
/// <see cref="DistractingDeviceSettings.SmashDelay"/> s, then destroys it (<c>Pickupable.RPC_Destroy</c>, runs on
/// the device's owner) and tells everyone (<see cref="DistractorNet.MsgSmashed"/>).</para>
/// </summary>
[HarmonyPatch]
internal static class DistractorLure
{
    private sealed class Lured
    {
        public uint DeviceId;
        public Pickupable Device;
        public float Since;
        public float FoundAt = -1f;
    }

    private static readonly Dictionary<NPC, Lured> LuredNpcs = new();
    private static readonly Dictionary<uint, float> BeepingUntil = new();

    /// <summary>The placed device with this network id, or null (not spawned / not ours / picked up).</summary>
    internal static Pickupable FindDevice(NetworkRunner runner, uint id)
    {
        try
        {
            if (runner == null || !runner.IsRunning || id == 0) return null;
            if (!runner.TryFindObject(new NetworkId { Raw = id }, out var obj) || obj == null || !obj.IsValid) return null;
            var p = obj.GetComponent<Pickupable>();
            if (p == null || p.customProperty == null || !p.customProperty.Contains(DistractingDeviceFeature.PlacedTag)) return null;
            return p;
        }
        catch { return null; }
    }

    internal static bool IsBeeping(uint id) => BeepingUntil.TryGetValue(id, out var until) && Time.time < until;

    internal static void OnBeep(NetworkRunner runner, uint id)
    {
        var device = FindDevice(runner, id);
        if (device == null) return;
        float seconds = DistractingDeviceFeature.BeepSeconds.Value;
        BeepingUntil[id] = Time.time + seconds;
        PlaySound(device, seconds);
        LureNpcs(device, id);
    }

    private static void PlaySound(Pickupable device, float seconds)
    {
        var old = device.transform.Find("CaliMods_DistractorSound");
        if (old != null) Object.Destroy(old.gameObject);
        var go = new GameObject("CaliMods_DistractorSound");
        go.transform.SetParent(device.transform, false); // goes away with the device
        var src = go.AddComponent<AudioSource>();
        src.clip = DistractingDeviceVisuals.Beep;
        src.loop = true;
        src.spatialBlend = 1f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 1f;
        src.maxDistance = DistractingDeviceFeature.HearingRange.Value * 1.5f;
        src.dopplerLevel = 0f;
        src.volume = DistractingDeviceSettings.Volume;
        src.Play();
        Object.Destroy(go, seconds);
    }

    private static void LureNpcs(Pickupable device, uint id)
    {
        Vector3 pos = device.transform.position;
        float range = DistractingDeviceFeature.HearingRange.Value;
        int max = DistractingDeviceFeature.MaxNpcs.Value;
        var candidates = Object.FindObjectsOfType<NPC>()
            .Where(n => CanBeLured(n) && Vector3.Distance(n.transform.position, pos) <= range)
            .OrderBy(n => Vector3.Distance(n.transform.position, pos))
            .ToList();
        if (max > 0 && candidates.Count > max) candidates = candidates.Take(max).ToList();
        foreach (var npc in candidates)
        {
            npc.CheckOutArea(pos);
            LuredNpcs[npc] = new Lured { DeviceId = id, Device = device, Since = Time.time };
        }
        if (candidates.Count > 0)
            Plugin.Log.LogInfo($"{DistractingDeviceFeature.DisplayName}: {candidates.Count} NPC(s) going to check it out.");
    }

    /// <summary>Calm, awake civilians we simulate (state authority) only: busy/alerted/police NPCs ignore it.</summary>
    private static bool CanBeLured(NPC n)
    {
        try
        {
            return n != null && n.HasStateAuthority && n.isReady && n.AI != null
                   && !n.knockedDown && !n.isTiedUp && !n.wakingUp && n.health > 0f
                   && !n.runAway && !n.surprised && !n.weaponActive && !n.callingCops && !n.runAtPlayer
                   && !n.isPolice && !n.isWanderingPolice && !n.isDeaf && !n.ignoreEverything && !n.sleeping
                   && n.currentAnger < n.thresholdToNoticePlayer * 0.5f;
        }
        catch { return false; }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NPC), "Update")]
    private static void AfterNpcUpdate(NPC __instance)
    {
        if (LuredNpcs.Count == 0 || !LuredNpcs.TryGetValue(__instance, out var lured)) return;
        PatchGuard.Run("Distracting device (NPC)", () => Watch(__instance, lured));
    }

    private static void Watch(NPC npc, Lured lured)
    {
        bool stillGoing = npc.HasStateAuthority && npc.checkOut && !npc.knockedDown && !npc.isTiedUp
                          && !npc.runAway && !npc.weaponActive && !npc.callingCops;
        if (!stillGoing || lured.Device == null || !lured.Device.Object || Time.time - lured.Since > DistractingDeviceSettings.GiveUpSeconds)
        {
            LuredNpcs.Remove(npc);
            return;
        }

        Vector3 d = lured.Device.transform.position - npc.transform.position;
        float flat = new Vector2(d.x, d.z).magnitude;
        bool atDevice = flat <= DistractingDeviceSettings.FoundDistance && Mathf.Abs(d.y) <= DistractingDeviceSettings.FoundHeight;
        // Couldn't get closer (device over an obstacle): standing at the end of the path, looking around nearby.
        bool atPathEnd = npc.animatorLookAround && Vector3.Distance(npc.transform.position, npc.currentDest) <= 1.5f && d.magnitude <= 4f;
        if (!atDevice && !atPathEnd) return;

        if (lured.FoundAt < 0f)
        {
            lured.FoundAt = Time.time;
            return;
        }
        if (Time.time - lured.FoundAt < DistractingDeviceSettings.SmashDelay) return;
        Smash(npc, lured);
    }

    private static void Smash(NPC npc, Lured lured)
    {
        var device = lured.Device;
        uint id = lured.DeviceId;
        foreach (var key in LuredNpcs.Where(kv => kv.Value.DeviceId == id).Select(kv => kv.Key).ToList())
            LuredNpcs.Remove(key);
        if (device == null || !device.Object) return;
        Plugin.Log.LogInfo($"{DistractingDeviceFeature.DisplayName}: '{npc.name}' found it and smashed it.");
        var runner = device.Runner;
        device.RPC_Destroy(false, false); // runs on the device's owner (state authority)
        DistractorNet.Broadcast(runner, DistractorNet.MsgSmashed, id);
    }
}
