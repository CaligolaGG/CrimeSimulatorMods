using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BepInEx.Configuration;
using CaliMods.Core;
using Fusion;
using Fusion.Sockets;
using I2.Loc;
using UnityEngine;

namespace CaliMods.Features.CarryHandoff;

/// <summary>
/// "Take big items from teammates": look at a teammate carrying a big item (piano, scooter, TV...: the game's
/// two-handed carry, <c>WeaponManager.isCarrying</c>) and hold E for 1.5 s to take it from them.
/// <para>Hand-over through Fusion's reliable data channel (key CALI/HAND), both players need the mod:
/// taker → carrier "take" [1]; the carrier's client checks it still carries something, ends its carry exactly like
/// the end of <c>PlayerInventory.DropHeavyItem</c> (nothing is spawned) and replies "give" [2][item asset name]
/// [damage][custom property]; the taker's client starts carrying that item like <c>FPP_Player.CarryHeavyItem</c>
/// (damage and property kept, <c>ActivateHeavyLoot</c>). If the taker can't carry by then, the item is dropped at
/// their feet instead, so it's never lost. [3] = "they let go / can't".</para>
/// </summary>
internal static class CarryHandoffFeature
{
    internal const string DisplayName = "Take big items from teammates";
    internal static ModFeature Feature;

    internal static void Register(ConfigFile config)
    {
        Feature = FeatureRegistry.Register(config, DisplayName,
            "Look at a teammate carrying something big (a piano, a scooter...) and hold E to take it from them. " +
            "Both of you need the mod.");
        CarryHandoffController.CreateHost();
    }
}

internal sealed class CarryHandoffController : MonoBehaviour
{
    internal const float HoldSeconds = 1.5f;
    private const float Reach = 2.6f;

    private static CarryHandoffController _instance;
    private FPP_Player _target;
    private bool _prompt;
    private float _waitUntil;

    internal static void CreateHost()
    {
        if (_instance != null) return;
        var go = new GameObject("CaliMods_CarryHandoff") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<CarryHandoffController>();
    }

    private void Update() => PatchGuard.Run("Take big item (update)", Tick);

    private void Tick()
    {
        var player = WorldManager.Instance != null ? WorldManager.Instance.localPlayer : null;
        if (player == null) { _target = null; return; }
        CarryHandoffNet.EnsureRegistered(player.Runner);

        var target = CarryHandoffFeature.Feature.IsOn() && CanTake(player) ? LookedAtCarrier(player) : null;
        if (target != _target)
        {
            if (_prompt) { player.interactUI.StopInteractFill(); player.interactUI.DestroyPrompts(); }
            _prompt = false;
            _target = target;
            if (target != null)
            {
                player.interactUI.SpawnPrompt(player.interactUI.GetAndReturnKey("Interact"), "Take " + CarriedName(target), hold: true);
                _prompt = true;
            }
        }
        if (target == null) return;

        if (player.rewiredPlayer.GetButton("Interact") && Time.time > _waitUntil)
        {
            player.interactUI.FillInteract(HoldSeconds);
            if (player.interactUI.interactCrosshairFilled)
            {
                player.interactUI.StopInteractFill();
                _waitUntil = Time.time + 2f; // one request at a time
                CarryHandoffNet.SendTake(player.Runner, target.Object.StateAuthority);
                player.InteractDelay();
            }
        }
        else if (_prompt)
        {
            player.interactUI.StopInteractFill();
        }
    }

    private static bool CanTake(FPP_Player p)
    {
        try
        {
            return !p.pauseActive && !p.minigameActive && !p.isDead && !p.drivingCar && !p.chatActive && p.canInteract
                   && !p.weaponManager.isCarrying && !p.weaponManager.furnitureMode && !Rideables.RideController.Riding
                   && Cursor.lockState == CursorLockMode.Locked;
        }
        catch { return false; }
    }

    /// <summary>Another player within reach in the crosshair who is carrying a big item.</summary>
    private static FPP_Player LookedAtCarrier(FPP_Player me)
    {
        var cam = me.cameraTransform;
        if (cam == null) return null;
        foreach (var h in Physics.RaycastAll(cam.position, cam.forward, Reach, ~0, QueryTriggerInteraction.Collide).OrderBy(h => h.distance))
        {
            if (h.collider == null || h.collider.transform.root == me.transform.root) continue;
            var other = h.collider.GetComponentInParent<FPP_Player>();
            if (other == null)
            {
                if (h.collider.isTrigger) continue; // look through trigger volumes
                return null;                         // a wall/object is in the way
            }
            try
            {
                if (other.Object == null || !other.Object.IsValid || other.isDead) return null;
                return other.weaponManager.isCarrying && !other.weaponManager.furnitureMode
                       && !string.IsNullOrEmpty(other.weaponManager.currentLootItem) ? other : null;
            }
            catch { return null; }
        }
        return null;
    }

    /// <summary>The carried item's name, from the networked holding-prefab name (carriedItem itself isn't synced).</summary>
    private static string CarriedName(FPP_Player carrier)
    {
        try
        {
            string holding = carrier.weaponManager.currentLootItem;
            var item = Computer.Instance?.itemScripts?.FirstOrDefault(i => i != null && i.itemHoldingPrefab != null && i.itemHoldingPrefab.name == holding);
            return item != null ? item.GetItemName(colored: true) : "it";
        }
        catch { return "it"; }
    }

    // --- Carrier / taker sides ---------------------------------------------------------------------------

    /// <summary>Carrier side: give our carried item away (true) and end our carry like DropHeavyItem does.</summary>
    internal static bool GiveAway(out string itemName, out float damage, out string property)
    {
        itemName = property = null;
        damage = 0f;
        var p = WorldManager.Instance != null ? WorldManager.Instance.localPlayer : null;
        if (p == null || !CarryHandoffFeature.Feature.IsOn()) return false;
        var w = p.weaponManager;
        try
        {
            if (p.isDead || !w.isCarrying || w.furnitureMode || w.carriedItem == null || Rideables.RideController.Riding) return false;
        }
        catch { return false; }
        itemName = w.carriedItem.name;
        damage = w.carriedItemDamage;
        property = w.carriedItemCustomProperty ?? "";
        w.carriedItemDamage = 0f;
        w.carriedItemCustomProperty = "";
        w.carriedItem = null;
        w.isCarrying = false;
        w.currentLootItem = "";
        p.inventory.ActivateCurrentSlot();
        p.ShowMessage("A teammate took it from you", 2.5f, "normal");
        Plugin.Log.LogInfo($"Take big item: gave '{itemName}' away.");
        return true;
    }

    /// <summary>Taker side: start carrying it (like CarryHeavyItem), or drop it at our feet if we can't anymore.</summary>
    internal static void Receive(string itemName, float damage, string property)
    {
        var p = WorldManager.Instance != null ? WorldManager.Instance.localPlayer : null;
        var item = FindItem(itemName);
        if (p == null || item == null)
        {
            Plugin.Log.LogWarning($"Take big item: couldn't find item '{itemName}'.");
            return;
        }
        bool free;
        try { free = !p.isDead && !p.weaponManager.isCarrying && !p.weaponManager.furnitureMode; } catch { free = false; }
        if (free)
        {
            p.weaponManager.carriedItemCustomProperty = property;
            p.weaponManager.carriedItemDamage = damage;
            p.weaponManager.ActivateHeavyLoot(item);
            p.makeNoiseWhileCarrying = true;
            Plugin.Log.LogInfo($"Take big item: took '{itemName}'.");
            return;
        }
        // Busy now: don't lose it.
        if (item.itemDropPrefab == null || p.Runner == null) return;
        var obj = p.Runner.Spawn(item.itemDropPrefab, p.transform.position + p.transform.forward * 0.8f + Vector3.up * 0.5f, Quaternion.identity);
        var pickup = obj != null ? obj.GetComponent<Pickupable>() : null;
        if (pickup != null) p.inventory.SetDroppedValues(pickup, damage, property);
    }

    internal static void Denied()
    {
        var p = WorldManager.Instance != null ? WorldManager.Instance.localPlayer : null;
        if (p != null) p.ShowMessage("They can't hand it over", 2f, "bad");
    }

    private static Item FindItem(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        var list = Computer.Instance != null ? Computer.Instance.itemScripts : null;
        return list?.FirstOrDefault(i => i != null && i.name == name)
               ?? Resources.FindObjectsOfTypeAll<Item>().FirstOrDefault(i => i != null && i.name == name);
    }
}

internal sealed class CarryHandoffNet : INetworkRunnerCallbacks
{
    private static readonly ReliableKey Key = ReliableKey.FromInts(0x43414C49, 0x48414E44, 1, 0); // "CALI" "HAND"
    private const byte MsgTake = 1, MsgGive = 2, MsgDeny = 3;
    private static readonly CarryHandoffNet Instance = new();
    private static NetworkRunner _registered;

    internal static void EnsureRegistered(NetworkRunner runner)
    {
        if (runner == null || ReferenceEquals(runner, _registered)) return;
        try { if (_registered != null) _registered.RemoveCallbacks(Instance); } catch { }
        runner.AddCallbacks(Instance);
        _registered = runner;
    }

    internal static void SendTake(NetworkRunner runner, PlayerRef carrier)
    {
        if (runner != null && runner.IsRunning) runner.SendReliableDataToPlayer(carrier, Key, new[] { MsgTake });
    }

    public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ArraySegment<byte> data) =>
        PatchGuard.Run("Take big item (receive)", () =>
        {
            if (key != Key || data.Array == null || data.Count < 1) return;
            var a = data.Array;
            int o = data.Offset;
            switch (a[o])
            {
                case MsgTake:
                    if (CarryHandoffController.GiveAway(out string name, out float dmg, out string prop))
                    {
                        var n = Encoding.UTF8.GetBytes(name);
                        var pr = Encoding.UTF8.GetBytes(prop);
                        var msg = new byte[1 + 2 + n.Length + 4 + 2 + pr.Length];
                        int i = 0;
                        msg[i++] = MsgGive;
                        BitConverter.GetBytes((ushort)n.Length).CopyTo(msg, i); i += 2;
                        n.CopyTo(msg, i); i += n.Length;
                        BitConverter.GetBytes(dmg).CopyTo(msg, i); i += 4;
                        BitConverter.GetBytes((ushort)pr.Length).CopyTo(msg, i); i += 2;
                        pr.CopyTo(msg, i);
                        runner.SendReliableDataToPlayer(player, Key, msg);
                    }
                    else runner.SendReliableDataToPlayer(player, Key, new[] { MsgDeny });
                    break;
                case MsgGive:
                {
                    int i = o + 1;
                    int nl = BitConverter.ToUInt16(a, i); i += 2;
                    string name2 = Encoding.UTF8.GetString(a, i, nl); i += nl;
                    float dmg2 = BitConverter.ToSingle(a, i); i += 4;
                    int pl = BitConverter.ToUInt16(a, i); i += 2;
                    string prop2 = Encoding.UTF8.GetString(a, i, pl);
                    CarryHandoffController.Receive(name2, dmg2, prop2);
                    break;
                }
                case MsgDeny:
                    CarryHandoffController.Denied();
                    break;
            }
        });

    public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
    {
        if (ReferenceEquals(runner, _registered)) _registered = null;
    }

    // Unused callbacks.
    public void OnPlayerJoined(NetworkRunner runner, PlayerRef player) { }
    public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    public void OnPlayerLeft(NetworkRunner runner, PlayerRef player) { }
    public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) { }
    public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
    public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason) { }
    public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
    public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
    public void OnInput(NetworkRunner runner, NetworkInput input) { }
    public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
    public void OnConnectedToServer(NetworkRunner runner) { }
    public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
    public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
    public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
    public void OnSceneLoadDone(NetworkRunner runner) { }
    public void OnSceneLoadStart(NetworkRunner runner) { }
}
