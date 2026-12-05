using System;
using System.Collections.Generic;
using CaliMods.Core;
using Fusion;
using Fusion.Sockets;

namespace CaliMods.Features.Chloroform;

/// <summary>
/// Asks the NPC's state authority (the host) to hold it, through Fusion 2's raw reliable data channel
/// (same technique as the grappling hook's rope; new RPCs can't be woven into the game).
/// Message: [type 1 = hold][NPC NetworkId.Raw: 4 bytes][seconds: float]. If the host doesn't have the mod,
/// the hold doesn't happen, but the knock-out (a game RPC) still does.
/// </summary>
internal sealed class ChloroformNet : INetworkRunnerCallbacks
{
    private static readonly ReliableKey Key = ReliableKey.FromInts(0x43414C49, 0x43484C52, 1, 0); // "CALI" "CHLR"
    private const byte MsgHold = 1;

    private static readonly ChloroformNet Instance = new();
    private static NetworkRunner _registered;

    internal static void EnsureRegistered(NetworkRunner runner)
    {
        if (runner == null || ReferenceEquals(runner, _registered)) return;
        try { if (_registered != null) _registered.RemoveCallbacks(Instance); } catch { }
        runner.AddCallbacks(Instance);
        _registered = runner;
    }

    /// <summary>Holds the NPC: directly if we are its authority, else asks its authority.</summary>
    internal static void RequestHold(NPC npc, float seconds) => PatchGuard.Run("Chloroform (send)", () =>
    {
        if (npc == null || npc.Object == null) return;
        if (npc.HasStateAuthority)
        {
            ChloroformHold.StartHold(npc, seconds);
            return;
        }
        var runner = npc.Runner;
        if (runner == null || !runner.IsRunning) return;
        var data = new byte[9];
        data[0] = MsgHold;
        BitConverter.GetBytes(npc.Object.Id.Raw).CopyTo(data, 1);
        BitConverter.GetBytes(seconds).CopyTo(data, 5);
        runner.SendReliableDataToPlayer(npc.Object.StateAuthority, Key, data);
    });

    public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ArraySegment<byte> data) =>
        PatchGuard.Run("Chloroform (receive)", () =>
        {
            if (key != Key || data.Array == null || data.Count < 9 || data.Array[data.Offset] != MsgHold) return;
            uint id = BitConverter.ToUInt32(data.Array, data.Offset + 1);
            float seconds = BitConverter.ToSingle(data.Array, data.Offset + 5);
            if (runner.TryFindObject(new NetworkId { Raw = id }, out var obj) && obj != null)
                ChloroformHold.StartHold(obj.GetComponent<NPC>(), seconds);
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
