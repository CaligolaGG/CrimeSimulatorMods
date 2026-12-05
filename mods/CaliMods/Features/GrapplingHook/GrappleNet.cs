using System;
using System.Collections.Generic;
using CaliMods.Core;
using CaliMods.Core.CustomItems;
using Fusion;
using Fusion.Sockets;
using UnityEngine;

namespace CaliMods.Features.GrapplingHook;

/// <summary>
/// Shows other players' ropes. New RPCs can't be added to the game's woven Fusion code, so this uses
/// Fusion 2's raw reliable data channel (<c>NetworkRunner.SendReliableDataToPlayer</c> →
/// <c>INetworkRunnerCallbacks.OnReliableDataReceived</c>) with our own <see cref="Key"/>.
/// Message: [type: 1 = attach, 2 = detach][player NetworkId.Raw: 4 bytes][anchor x,y,z: 3 floats].
/// Late joiners get the current state in <c>OnPlayerJoined</c>. Players without the mod ignore unknown
/// reliable data. The climbing animation itself is the game's networked ladder layer, set by GrappleController.
/// </summary>
internal sealed class GrappleNet : INetworkRunnerCallbacks
{
    private static readonly ReliableKey Key = ReliableKey.FromInts(0x43414C49, 0x47524150, 1, 0); // "CALI" "GRAP"
    private const byte MsgAttach = 1, MsgDetach = 2;

    private static readonly GrappleNet Instance = new();
    private static NetworkRunner _registered;

    private sealed class RemoteRope
    {
        public Vector3 Anchor;
        public GameObject Rope, Hook;
    }
    private static readonly Dictionary<uint, RemoteRope> Remote = new();

    internal static void EnsureRegistered(NetworkRunner runner)
    {
        if (runner == null || ReferenceEquals(runner, _registered))
            return;
        try { if (_registered != null) _registered.RemoveCallbacks(Instance); } catch { }
        runner.AddCallbacks(Instance);
        _registered = runner;
        ClearRemote();
    }

    internal static void SendAttach(FPP_Player player, Vector3 anchor) => Broadcast(player, Build(MsgAttach, player, anchor), null);

    internal static void SendDetach(FPP_Player player) => Broadcast(player, Build(MsgDetach, player, Vector3.zero), null);

    private static byte[] Build(byte type, FPP_Player player, Vector3 anchor)
    {
        var data = new byte[17];
        data[0] = type;
        BitConverter.GetBytes(player.Object.Id.Raw).CopyTo(data, 1);
        BitConverter.GetBytes(anchor.x).CopyTo(data, 5);
        BitConverter.GetBytes(anchor.y).CopyTo(data, 9);
        BitConverter.GetBytes(anchor.z).CopyTo(data, 13);
        return data;
    }

    private static void Broadcast(FPP_Player player, byte[] data, PlayerRef? only) => PatchGuard.Run("Grappling hook (send)", () =>
    {
        var runner = player != null ? player.Runner : null;
        if (runner == null || !runner.IsRunning || player.Object == null)
            return;
        foreach (var target in runner.ActivePlayers)
        {
            if (target == runner.LocalPlayer || (only.HasValue && target != only.Value))
                continue;
            runner.SendReliableDataToPlayer(target, Key, data);
        }
    });

    public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ArraySegment<byte> data) =>
        PatchGuard.Run("Grappling hook (receive)", () =>
        {
            if (key != Key || data.Array == null || data.Count < 17)
                return;
            var a = data.Array;
            int o = data.Offset;
            byte type = a[o];
            uint id = BitConverter.ToUInt32(a, o + 1);
            if (type == MsgAttach)
            {
                var anchor = new Vector3(BitConverter.ToSingle(a, o + 5), BitConverter.ToSingle(a, o + 9), BitConverter.ToSingle(a, o + 13));
                if (!Remote.TryGetValue(id, out var rope))
                    Remote[id] = rope = new RemoteRope();
                rope.Anchor = anchor;
            }
            else if (type == MsgDetach)
            {
                RemoveRemote(id);
            }
        });

    public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
    {
        var local = GrappleController.HangingPlayer;
        if (local != null && player != runner.LocalPlayer)
            Broadcast(local, Build(MsgAttach, local, GrappleController.Anchor), player);
    }

    /// <summary>Draws remote ropes from each hanging player's hands to their anchor (called every frame).</summary>
    internal static void UpdateRemoteRopes()
    {
        if (Remote.Count == 0)
            return;
        var runner = _registered;
        List<uint> gone = null;
        foreach (var kv in Remote)
        {
            FPP_Player other = null;
            if (runner != null && runner.IsRunning && runner.TryFindObject(new NetworkId { Raw = kv.Key }, out var obj) && obj != null)
                other = obj.GetComponent<FPP_Player>();
            if (other == null || !GrapplingHookFeature.Feature.IsOn())
            {
                (gone ??= new List<uint>()).Add(kv.Key);
                continue;
            }
            var r = kv.Value;
            if (r.Rope == null) r.Rope = HookVisuals.BuildRope();
            if (r.Hook == null) r.Hook = HookVisuals.BuildModel(null);
            Vector3 from = other.transform.position + Vector3.up * GrapplingHookSettings.HandHeight + other.transform.forward * 0.25f;
            HookVisuals.StretchRope(r.Rope, from, r.Anchor);
            r.Hook.transform.position = r.Anchor;
            ItemArt.SetSize(r.Hook.transform, GrapplingHookSettings.WorldModelScale);
            var dir = r.Anchor - from;
            if (dir.sqrMagnitude > 0.0001f)
                r.Hook.transform.rotation = Quaternion.FromToRotation(Vector3.up, dir.normalized);
        }
        if (gone != null)
            foreach (var id in gone)
                RemoveRemote(id);
    }

    private static void RemoveRemote(uint id)
    {
        if (!Remote.TryGetValue(id, out var r))
            return;
        if (r.Rope != null) UnityEngine.Object.Destroy(r.Rope);
        if (r.Hook != null) UnityEngine.Object.Destroy(r.Hook);
        Remote.Remove(id);
    }

    private static void ClearRemote()
    {
        foreach (var id in new List<uint>(Remote.Keys))
            RemoveRemote(id);
    }

    public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
    {
        if (ReferenceEquals(runner, _registered)) _registered = null;
        ClearRemote();
    }

    // Unused callbacks.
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
