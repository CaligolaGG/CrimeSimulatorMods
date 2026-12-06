using System.Collections.Generic;
using CaliMods.Core;
using CaliMods.Core.CustomItems;
using HarmonyLib;
using UnityEngine;

namespace CaliMods.Features.DistractingDevice;

/// <summary>
/// Local player's distracting device. The inventory copy has two states, kept in its slot property
/// (<c>ItemSlot.customPropertyPerItem</c>, saved with the inventory):
/// <list type="bullet">
/// <item>device (the item's tag): left click ("Use") on a floor/wall within reach spawns the base prefab there
/// (<c>Runner.Spawn</c> + <c>SetDroppedValues</c> with <see cref="DistractingDeviceFeature.PlacedTag"/>, made
/// kinematic and oriented to the surface: the custom model's +Y faces out) and the slot becomes...</item>
/// <item>remote (tag + "_remote:" + the device's NetworkId): left click broadcasts a beep (<see cref="DistractorNet"/>).</item>
/// </list>
/// Upkeep: a remote whose device no longer exists for a few seconds (smashed, picked up, map left) is removed:
/// the item is lost unless someone picked the device up. Picking a placed device up strips "_placed" (it's a
/// normal device again). A dropped remote is destroyed (the device stays where it is), so copies never multiply.
/// </summary>
internal sealed class DistractingDeviceController : MonoBehaviour
{
    private static DistractingDeviceController _instance;

    private FPP_Player _player;
    private GameObject _handDevice, _handRemote;
    private float _kick;
    private int _hintState = -1; // last hint shown: -1 none, 0 device, 1 remote
    private float _upkeepTimer;

    private static readonly Dictionary<uint, float> MissingSince = new();
    private static readonly HashSet<uint> SmashedIds = new();
    internal static readonly List<Pickupable> DroppedRemotes = new();
    internal static float LastLocalPickup = -100f;

    internal static void CreateHost()
    {
        if (_instance != null) return;
        var go = new GameObject("CaliMods_DistractingDeviceController") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<DistractingDeviceController>();
    }

    internal static void OnSmashed(uint id) => SmashedIds.Add(id);

    private void Update() => PatchGuard.Run("Distracting device (update)", Tick);

    private void LateUpdate() => PatchGuard.Run("Distracting device (visuals)", UpdateHandModels);

    private void Tick()
    {
        DestroyDroppedRemotes();
        var wm = WorldManager.Instance;
        var player = wm != null ? wm.localPlayer : null;
        _player = player;
        if (player == null) return;
        DistractorNet.EnsureRegistered(player.Runner);

        _upkeepTimer -= Time.deltaTime;
        if (_upkeepTimer <= 0f)
        {
            _upkeepTimer = 0.5f;
            Upkeep(player);
        }

        if (!DistractingDeviceFeature.Feature.IsOn() || !CustomItemRegistry.IsHolding(player.inventory, DistractingDeviceFeature.Def))
        {
            _hintState = -1;
            return;
        }
        var slot = player.inventory.itemSlots[player.inventory.currentItemIndex];
        bool remote = TryGetRemoteId(slot, out uint deviceId);
        ShowHint(player, remote);

        if (!CanInput(player) || !player.rewiredPlayer.GetButtonDown("Use"))
            return;
        if (!DistractingDeviceFeature.HasSkill(player, out string skill))
        {
            player.ShowMessage($"You need the '{skill}' skill to use this", 2.5f, "bad");
            return;
        }
        if (remote) Trigger(player, deviceId);
        else Place(player, slot);
    }

    private void ShowHint(FPP_Player player, bool remote)
    {
        int state = remote ? 1 : 0;
        if (state == _hintState) return;
        _hintState = state;
        player.ShowMessage(remote ? "Left click: make the device beep" : "Left click: stick it on a floor or wall", 2.5f, "good");
    }

    // --- Placing --------------------------------------------------------------------------------------------

    private static void Place(FPP_Player player, ItemSlot slot)
    {
        if (!FindSurface(player, out var hit))
        {
            player.ShowMessage("Aim at a floor or wall nearby", 2f, "bad");
            return;
        }
        var runner = player.Runner;
        var prefab = slot.assignedItem != null ? slot.assignedItem.itemDropPrefab : null;
        if (runner == null || !runner.IsRunning || prefab == null) return;

        var rotation = Quaternion.FromToRotation(Vector3.up, hit.normal);
        Vector3 position = hit.point + hit.normal * DistractingDeviceSettings.SurfaceOffset;
        var obj = runner.Spawn(prefab, position, rotation);
        var pickup = obj != null ? obj.GetComponent<Pickupable>() : null;
        if (pickup == null) return;

        player.inventory.SetDroppedValues(pickup, slot.ReturnCurrentDamage(), DistractingDeviceFeature.PlacedTag);
        pickup.RPC_SetToKinematic(true);
        obj.transform.SetPositionAndRotation(position, rotation);
        CustomItemPatches.TryDecorate(pickup);

        slot.customPropertyPerItem[slot.amount - 1] = DistractingDeviceFeature.RemotePrefix + obj.Id.Raw;
        MissingSince.Remove(obj.Id.Raw);
        try { player.RPC_DropItemSound(0); } catch { }
        player.ShowMessage("Device placed. Left click with the remote to make it beep", 3f, "good");
        Plugin.Log.LogInfo($"{DistractingDeviceFeature.DisplayName}: placed at {position} (id {obj.Id.Raw}).");
    }

    /// <summary>Nearest solid, static surface in front of the camera within reach (not players, NPCs or items).</summary>
    private static bool FindSurface(FPP_Player player, out RaycastHit result)
    {
        result = default;
        var cam = player.cameraTransform;
        var hits = Physics.RaycastAll(cam.position, cam.forward, DistractingDeviceSettings.PlaceDistance, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        var root = player.transform.root;
        foreach (var h in hits)
        {
            if (h.collider == null || h.collider.transform.root == root) continue;          // ourselves
            if (h.collider.GetComponentInParent<FPP_Player>() != null) continue;           // other players: look past
            if (h.collider.GetComponentInParent<NPC>() != null || h.collider.GetComponent<NPC_Hitbox>() != null) return false;
            if (h.collider.GetComponentInParent<Pickupable>() != null) return false;       // items move
            if (h.rigidbody != null && !h.rigidbody.isKinematic) return false;
            result = h;
            return true;
        }
        return false;
    }

    // --- Remote ---------------------------------------------------------------------------------------------

    private void Trigger(FPP_Player player, uint id)
    {
        var device = DistractorLure.FindDevice(player.Runner, id);
        if (device == null)
        {
            player.ShowMessage("The device isn't responding", 2f, "bad");
            return;
        }
        if (DistractorLure.IsBeeping(id))
        {
            player.ShowMessage("It's already beeping", 1.5f, "bad");
            return;
        }
        _kick = 1f;
        DistractorNet.Broadcast(player.Runner, DistractorNet.MsgBeep, id);
    }

    internal static bool TryGetRemoteId(ItemSlot slot, out uint id)
    {
        id = 0;
        if (slot == null || slot.customPropertyPerItem == null || slot.amount <= 0 || slot.customPropertyPerItem.Count < slot.amount)
            return false;
        return TryParseRemote(slot.customPropertyPerItem[slot.amount - 1], out id);
    }

    internal static bool IsRemoteProperty(string prop) => TryParseRemote(prop, out _);

    private static bool TryParseRemote(string prop, out uint id)
    {
        id = 0;
        if (string.IsNullOrEmpty(prop)) return false;
        int i = prop.IndexOf(DistractingDeviceFeature.RemotePrefix, System.StringComparison.Ordinal);
        if (i < 0) return false;
        i += DistractingDeviceFeature.RemotePrefix.Length;
        int end = i;
        while (end < prop.Length && char.IsDigit(prop[end])) end++;
        return uint.TryParse(prop.Substring(i, end - i), out id);
    }

    /// <summary>Removes remotes whose device has been gone for a few seconds (smashed, picked up, left behind).</summary>
    private static void Upkeep(FPP_Player player)
    {
        var wm = WorldManager.Instance;
        var inv = player.inventory;
        if (wm == null || inv == null || inv.itemSlots == null || !wm.isReadyToPlay() || player.Runner == null || !player.Runner.IsRunning)
            return;
        for (int s = 0; s < inv.itemSlots.Count; s++)
        {
            var slot = inv.itemSlots[s];
            if (!TryGetRemoteId(slot, out uint id)) continue;
            if (DistractorLure.FindDevice(player.Runner, id) != null)
            {
                MissingSince.Remove(id);
                continue;
            }
            if (!MissingSince.TryGetValue(id, out float since))
            {
                MissingSince[id] = Time.time;
                continue;
            }
            if (Time.time - since < 2.5f) continue;

            MissingSince.Remove(id);
            slot.RemoveFromSlot();
            if (s == inv.currentItemIndex) inv.ActivateCurrentSlot();
            if (SmashedIds.Remove(id))
                player.ShowMessage("Someone found your distracting device and smashed it", 3.5f, "bad");
            else if (Time.time - LastLocalPickup > 6f)
                player.ShowMessage("Your distracting device is gone", 3f, "bad");
            Plugin.Log.LogInfo($"{DistractingDeviceFeature.DisplayName}: device {id} is gone, remote removed.");
        }
    }

    private static void DestroyDroppedRemotes()
    {
        if (DroppedRemotes.Count == 0) return;
        foreach (var p in DroppedRemotes)
        {
            try { if (p != null && p.Object && p.HasStateAuthority) p.RPC_Destroy(false, false); }
            catch { }
        }
        DroppedRemotes.Clear();
    }

    // --- Conditions -----------------------------------------------------------------------------------------

    private static bool CanInput(FPP_Player p) =>
        !p.pauseActive && !p.minigameActive && !SafeIsDead(p) && !p.drivingCar && !p.chatActive
        && Cursor.lockState == CursorLockMode.Locked && !p.characterController.pause
        && (p.radialMenuManager == null || !p.radialMenuManager.anyMenuActive);

    private static bool SafeIsDead(FPP_Player p)
    {
        try { return p.isDead; } catch { return false; }
    }

    // --- First-person models --------------------------------------------------------------------------------

    private void UpdateHandModels()
    {
        var player = _player;
        bool holding = player != null && !SafeIsDead(player) && DistractingDeviceFeature.Feature.IsOn()
                       && CustomItemRegistry.IsHolding(player.inventory, DistractingDeviceFeature.Def);
        bool remote = holding && TryGetRemoteId(player.inventory.itemSlots[player.inventory.currentItemIndex], out _);

        if (player == null)
        {
            if (_handDevice != null) Destroy(_handDevice);
            if (_handRemote != null) Destroy(_handRemote);
            _handDevice = _handRemote = null;
            return;
        }
        if (holding && _handDevice == null)
        {
            int layer = player.weaponManager != null && player.weaponManager.currentWeapon != null
                ? player.weaponManager.currentWeapon.gameObject.layer : player.cameraTransform.gameObject.layer;
            _handDevice = DistractingDeviceVisuals.BuildDevice(player.cameraTransform);
            _handRemote = DistractingDeviceVisuals.BuildRemote(player.cameraTransform);
            ItemArt.SetLayer(_handDevice, layer);
            ItemArt.SetLayer(_handRemote, layer);
        }
        if (_handDevice == null) return;

        SetShown(_handDevice, holding && !remote);
        SetShown(_handRemote, holding && remote);
        if (!holding) { _kick = 0f; return; }

        _kick = Mathf.MoveTowards(_kick, 0f, Time.deltaTime * 6f);
        var model = remote ? _handRemote : _handDevice;
        model.transform.localPosition = DistractingDeviceSettings.HandOffset + Vector3.forward * (DistractingDeviceSettings.RemotePressKick * _kick);
        model.transform.localRotation = Quaternion.Euler(remote ? DistractingDeviceSettings.HandRemoteRotation : DistractingDeviceSettings.HandDeviceRotation);
        ItemArt.SetSize(model.transform, remote ? DistractingDeviceSettings.HandRemoteScale : DistractingDeviceSettings.HandDeviceScale);
    }

    private static void SetShown(GameObject go, bool shown)
    {
        if (go != null && go.activeSelf != shown) go.SetActive(shown);
    }
}

/// <summary>Pickup/drop patches of the distracting device (see <see cref="DistractingDeviceController"/>).</summary>
[HarmonyPatch]
internal static class DistractorItemPatches
{
    // --- Pickup / drop --------------------------------------------------------------------------------------

    /// <summary>Picking up a placed device: it's a normal device again.</summary>
    [HarmonyPostfix, HarmonyPatch(typeof(ItemSlot), nameof(ItemSlot.AssignItem))]
    private static void AfterAssignItem(ItemSlot __instance, string customProperty)
    {
        if (string.IsNullOrEmpty(customProperty) || DistractingDeviceFeature.Def == null || !customProperty.Contains(DistractingDeviceFeature.PlacedTag))
            return;
        PatchGuard.Run("Distracting device (pickup)", () =>
        {
            var props = __instance.customPropertyPerItem;
            for (int i = 0; i < props.Count; i++)
                if (props[i] != null && props[i].Contains(DistractingDeviceFeature.PlacedTag))
                    props[i] = props[i].Replace(DistractingDeviceFeature.PlacedTag, DistractingDeviceFeature.Def.Tag);
            var local = WorldManager.Instance != null ? WorldManager.Instance.localPlayer : null;
            if (local != null && __instance.inventory == local.inventory)
                DistractingDeviceController.LastLocalPickup = Time.time;
        });
    }

    /// <summary>A dropped remote goes away (next frame: the drop code keeps using the pickup after this call).</summary>
    [HarmonyPostfix, HarmonyPatch(typeof(PlayerInventory), nameof(PlayerInventory.SetDroppedValues))]
    private static void AfterSetDroppedValues(PlayerInventory __instance, Pickupable item, string customProperty)
    {
        if (item == null || DistractingDeviceFeature.Def == null || !DistractingDeviceController.IsRemoteProperty(customProperty))
            return;
        DistractingDeviceController.DroppedRemotes.Add(item);
        PatchGuard.Run("Distracting device (drop)", () =>
            __instance.player.ShowMessage("You got rid of the remote. The device stays where it is: pick it up to get it back", 4f, "bad"));
    }
}
