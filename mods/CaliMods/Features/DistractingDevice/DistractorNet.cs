using System;
using System.Collections.Generic;
using CaliMods.Core;
using Fusion;
using Fusion.Sockets;

namespace CaliMods.Features.DistractingDevice;

/// <summary>
/// Distracting device messages, through Fusion 2's raw reliable data channel (same technique as the hook's rope).
/// Message: [type][device NetworkId.Raw: 4 bytes].
/// <list type="bullet">
/// <item>Beep (1): sent by the remote's owner to every player and handled locally too: everyone hears it, and
/// each client lures the NPCs it has state authority over (the host's, in practice).</item>
/// <item>Smashed (2): sent by the client whose NPC smashed it, so the owner gets the right message.</item>
/// </list>
/// Players without the mod hear nothing and their NPCs don't react.
/// </summary>
internal sealed class DistractorNet : INetworkRunnerCallbacks
{
    private static readonly ReliableKey Key = ReliableKey.FromInts(0x43414C49, 0x44495354, 1, 0); // "CALI" "DIST"
    internal const byte MsgBeep = 1;
    internal const byte MsgSmashed = 2;

    private static readonly DistractorNet Instance = new();
    private static NetworkRunner _registered;

    internal static void EnsureRegistered(NetworkRunner runner)
    {
        if (runner == null || ReferenceEquals(runner, _registered)) return;
        try { if (_registered != null) _registered.RemoveCallbacks(Instance); } catch { }
        runner.AddCallbacks(Instance);
        _registered = runner;
    }

    /// <summary>Sends to every other player, then handles it locally.</summary>
    internal static void Broadcast(NetworkRunner runner, byte type, uint deviceId) => PatchGuard.Run("Distracting device (send)", () =>
    {
        if (runner == null || !runner.IsRunning) return;
        var data = new byte[5];
        data[0] = type;
        BitConverter.GetBytes(deviceId).CopyTo(data, 1);
        foreach (var p in runner.ActivePlayers)
            if (p != runner.LocalPlayer)
                runner.SendReliableDataToPlayer(p, Key, data);
        Handle(runner, type, deviceId);
    });

    private static void Handle(NetworkRunner runner, byte type, uint deviceId)
    {
        switch (type)
        {
            case MsgBeep:
                DistractorLure.OnBeep(runner, deviceId);
                break;
            case MsgSmashed:
                DistractingDeviceController.OnSmashed(deviceId);
                break;
        }
    }

    public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ArraySegment<byte> data) =>
        PatchGuard.Run("Distracting device (receive)", () =>
        {
            if (key != Key || data.Array == null || data.Count < 5) return;
            Handle(runner, data.Array[data.Offset], BitConverter.ToUInt32(data.Array, data.Offset + 1));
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
