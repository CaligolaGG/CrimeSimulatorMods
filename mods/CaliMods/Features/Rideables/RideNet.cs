using System;
using System.Collections.Generic;
using CaliMods.Core;
using Fusion;
using Fusion.Sockets;
using UnityEngine;

namespace CaliMods.Features.Rideables;

/// <summary>
/// Shows other players' rides. The rider owns and moves the real bike, but the game doesn't replicate a
/// kinematic pickup's movement reliably, so other players saw it stay behind. So the rider also sends,
/// through Fusion 2's reliable data channel (key CALI/RIDE, like the hook's rope):
/// <list type="bullet">
/// <item>Start [1][rider id][bike id][kind][align yaw][foot xyz]: who rides what, and the bike's geometry;</item>
/// <item>Pose [2][rider id][heading][lean][ground normal xyz], ~15 times per second;</item>
/// <item>Stop [3][rider id][bike id][pos xyz][rot xyzw]: where the bike was left.</item>
/// </list>
/// Every mod client then poses the bike under the rider's (synced) position each LateUpdate, with the same
/// math as the rider (<see cref="RideController.ComputePose"/>), and raises the rider's body onto it (body lean stays local: the game re-aims that transform every frame). A left
/// bike is kept at its final pose until it moves, is ridden again or disappears. Late joiners get a Start.
/// Players without the mod see whatever the game syncs.
/// </summary>
internal sealed class RideNet : INetworkRunnerCallbacks
{
    private static readonly ReliableKey Key = ReliableKey.FromInts(0x43414C49, 0x52494445, 1, 0); // "CALI" "RIDE"
    private const byte MsgStart = 1, MsgPose = 2, MsgStop = 3, MsgPassenger = 4;
    private const float PoseInterval = 1f / 15f;

    private sealed class RemoteRide
    {
        public uint BikeId;
        public RideKind Kind;
        public float AlignYaw, Heading, Lean, TargetHeading, TargetLean;
        public Vector3 Foot, Normal = Vector3.up, TargetNormal = Vector3.up;
        public bool HasPose;
    }

    private static readonly RideNet Instance = new();
    private static NetworkRunner _registered;
    private static readonly Dictionary<uint, RemoteRide> Rides = new();               // by rider id
    private static readonly Dictionary<uint, (Vector3 Pos, Quaternion Rot)> Left = new(); // by bike id
    private static float _nextPose;

    internal static void EnsureRegistered(NetworkRunner runner)
    {
        if (runner == null || ReferenceEquals(runner, _registered)) return;
        try { if (_registered != null) _registered.RemoveCallbacks(Instance); } catch { }
        runner.AddCallbacks(Instance);
        _registered = runner;
        Rides.Clear();
        Left.Clear();
    }

    // --- Sending (rider) ------------------------------------------------------------------------------------

    internal static void SendStart(FPP_Player player, Pickupable bike, RideKind kind, float alignYaw, Vector3 foot, PlayerRef? only = null) =>
        PatchGuard.Run("Ride (send start)", () =>
        {
            var data = new byte[26];
            data[0] = MsgStart;
            Put(data, 1, player.Object.Id.Raw);
            Put(data, 5, bike.Object.Id.Raw);
            data[9] = (byte)kind;
            Put(data, 10, alignYaw);
            Put(data, 14, foot);
            Send(player.Runner, data, only);
            _nextPose = 0f;
        });

    internal static void SendPose(FPP_Player player, float heading, float lean, Vector3 normal)
    {
        if (Time.time < _nextPose) return;
        _nextPose = Time.time + PoseInterval;
        PatchGuard.Run("Ride (send pose)", () =>
        {
            var data = new byte[25];
            data[0] = MsgPose;
            Put(data, 1, player.Object.Id.Raw);
            Put(data, 5, heading);
            Put(data, 9, lean);
            Put(data, 13, normal);
            Send(player.Runner, data, null);
        });
    }

    internal static void SendStop(FPP_Player player, Pickupable bike) => PatchGuard.Run("Ride (send stop)", () =>
    {
        if (player == null || bike == null || player.Object == null || bike.Object == null || !bike.Object.IsValid) return;
        var data = new byte[37];
        data[0] = MsgStop;
        Put(data, 1, player.Object.Id.Raw);
        Put(data, 5, bike.Object.Id.Raw);
        Put(data, 9, bike.transform.position);
        var r = bike.transform.rotation;
        Put(data, 21, r.x); Put(data, 25, r.y); Put(data, 29, r.z); Put(data, 33, r.w);
        Send(player.Runner, data, null);
    });

    private static void Send(NetworkRunner runner, byte[] data, PlayerRef? only)
    {
        if (runner == null || !runner.IsRunning) return;
        if (only.HasValue)
        {
            runner.SendReliableDataToPlayer(only.Value, Key, data);
            return;
        }
        foreach (var p in runner.ActivePlayers)
            if (p != runner.LocalPlayer)
                runner.SendReliableDataToPlayer(p, Key, data);
    }

    // --- Receiving ------------------------------------------------------------------------------------------

    public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ArraySegment<byte> data) =>
        PatchGuard.Run("Ride (receive)", () =>
        {
            if (key != Key || data.Array == null || data.Count < 5) return;
            var a = data.Array;
            int o = data.Offset;
            uint rider = BitConverter.ToUInt32(a, o + 1);
            switch (a[o])
            {
                case MsgStart when data.Count >= 26:
                {
                    uint bike = BitConverter.ToUInt32(a, o + 5);
                    Left.Remove(bike);
                    Rides[rider] = new RemoteRide
                    {
                        BikeId = bike,
                        Kind = (RideKind)a[o + 9],
                        AlignYaw = BitConverter.ToSingle(a, o + 10),
                        Foot = GetV(a, o + 14),
                    };
                    break;
                }
                case MsgPose when data.Count >= 25:
                    if (!Rides.TryGetValue(rider, out var ride)) return;
                    ride.TargetHeading = BitConverter.ToSingle(a, o + 5);
                    ride.TargetLean = BitConverter.ToSingle(a, o + 9);
                    ride.TargetNormal = GetV(a, o + 13);
                    if (!ride.HasPose)
                    {
                        ride.Heading = ride.TargetHeading;
                        ride.Lean = ride.TargetLean;
                        ride.Normal = ride.TargetNormal;
                        ride.HasPose = true;
                    }
                    break;
                case MsgPassenger when data.Count >= 10:
                    IgnorePlayers(runner, rider, BitConverter.ToUInt32(a, o + 5), a[o + 9] != 0);
                    break;
                case MsgStop when data.Count >= 37:
                {
                    uint bike = BitConverter.ToUInt32(a, o + 5);
                    ResetRider(runner, rider);
                    Rides.Remove(rider);
                    var rot = new Quaternion(BitConverter.ToSingle(a, o + 21), BitConverter.ToSingle(a, o + 25),
                                             BitConverter.ToSingle(a, o + 29), BitConverter.ToSingle(a, o + 33));
                    Left[bike] = (GetV(a, o + 9), rot);
                    break;
                }
            }
        });

    /// <summary>Called every LateUpdate on every client: places other players' bikes under them.</summary>
    internal static void UpdateRemote()
    {
        var runner = _registered;
        if (runner == null || !runner.IsRunning) return;
        if (Rides.Count > 0)
        {
            List<uint> gone = null;
            foreach (var kv in Rides)
            {
                var ride = kv.Value;
                var player = Find<FPP_Player>(runner, kv.Key);
                var bike = Find<Pickupable>(runner, ride.BikeId);
                if (player == null || bike == null)
                {
                    (gone ??= new List<uint>()).Add(kv.Key);
                    continue;
                }
                if (bike.HasStateAuthority) continue; // it's ours now (we took it over): the rider code moves it
                float k = 1f - Mathf.Exp(-15f * Time.deltaTime); // smooth between the 15 Hz updates
                ride.Heading = Mathf.LerpAngle(ride.Heading, ride.HasPose ? ride.TargetHeading : player.transform.eulerAngles.y, k);
                ride.Lean = Mathf.Lerp(ride.Lean, ride.TargetLean, k);
                ride.Normal = Vector3.Slerp(ride.Normal, ride.TargetNormal, k);
                RideController.ComputePose(player.transform.position, ride.Heading, ride.Lean, ride.Normal, ride.AlignYaw, ride.Foot,
                                           bike.transform.lossyScale, out var pos, out var rot);
                RideController.SetBikeTransform(bike, pos, rot);
                if (player.characterHolder != null) // onto the saddle / deck (the crouch on bikes is the game's networked flag)
                    player.characterHolder.localPosition = Vector3.up * RideController.RiderHeight(ride.Kind);
            }
            if (gone != null)
                foreach (var id in gone) { ResetRider(runner, id); Rides.Remove(id); }
        }
        if (Left.Count > 0)
        {
            List<uint> done = null;
            foreach (var kv in Left)
            {
                var bike = Find<Pickupable>(runner, kv.Key);
                if (bike == null || bike.HasStateAuthority || bike.blockPickup) { (done ??= new List<uint>()).Add(kv.Key); continue; }
                RideController.SetBikeTransform(bike, kv.Value.Pos, kv.Value.Rot);
            }
            if (done != null) foreach (var id in done) Left.Remove(id);
        }
    }

    private static void ResetRider(NetworkRunner runner, uint riderId)
    {
        var player = Find<FPP_Player>(runner, riderId);
        if (player != null && player.characterHolder != null && !player.HasStateAuthority)
            player.characterHolder.localPosition = Vector3.zero;
    }

    // --- Passengers ------------------------------------------------------------------------------------------

    /// <summary>The (other) player riding this bike, from their Start message.</summary>
    internal static bool RiderOfBike(uint bikeId, out uint riderId)
    {
        foreach (var kv in Rides)
            if (kv.Value.BikeId == bikeId) { riderId = kv.Key; return true; }
        riderId = 0;
        return false;
    }

    /// <summary>Current (smoothed) ride of another player: bike, heading, kind. False once they got off.</summary>
    internal static bool TryGetRide(uint riderId, out uint bikeId, out float heading, out RideKind kind)
    {
        bikeId = 0; heading = 0f; kind = RideKind.None;
        if (!Rides.TryGetValue(riderId, out var r)) return false;
        bikeId = r.BikeId; heading = r.Heading; kind = r.Kind;
        return true;
    }

    internal static FPP_Player FindPlayer(uint id) => _registered != null ? Find<FPP_Player>(_registered, id) : null;

    /// <summary>Passenger on/off [4][passenger id][rider id][on]: everyone ignores collisions between the two players.</summary>
    internal static void SendPassenger(FPP_Player passenger, uint riderId, bool on) => PatchGuard.Run("Ride (send passenger)", () =>
    {
        var data = new byte[10];
        data[0] = MsgPassenger;
        Put(data, 1, passenger.Object.Id.Raw);
        Put(data, 5, riderId);
        data[9] = (byte)(on ? 1 : 0);
        Send(passenger.Runner, data, null);
        IgnorePlayers(passenger.Runner, passenger.Object.Id.Raw, riderId, on);
    });

    private static void IgnorePlayers(NetworkRunner runner, uint a, uint b, bool on)
    {
        var pa = Find<FPP_Player>(runner, a);
        var pb = Find<FPP_Player>(runner, b);
        if (pa == null || pb == null) return;
        foreach (var ca in pa.GetComponentsInChildren<Collider>(true))
        foreach (var cb in pb.GetComponentsInChildren<Collider>(true))
            if (ca != null && cb != null) Physics.IgnoreCollision(ca, cb, on);
        // Ground checks are queries, which IgnoreCollision doesn't cover: on other clients the passenger's solid
        // colliders are switched off while seated, so the rider can't end up standing on them.
        if (!pa.HasStateAuthority)
            foreach (var c in pa.GetComponentsInChildren<Collider>(true))
                if (c != null && !c.isTrigger && c.GetComponent<NPC_Hitbox>() == null) c.enabled = !on;
    }

    private static T Find<T>(NetworkRunner runner, uint id) where T : Component
    {
        try
        {
            if (id == 0 || !runner.TryFindObject(new NetworkId { Raw = id }, out var obj) || obj == null || !obj.IsValid) return null;
            return obj.GetComponent<T>();
        }
        catch { return null; }
    }

    // --- Late joiners / shutdown ----------------------------------------------------------------------------

    public void OnPlayerJoined(NetworkRunner runner, PlayerRef player) => PatchGuard.Run("Ride (late join)", () =>
    {
        if (player == runner.LocalPlayer) return;
        if (RideController.CurrentRide(out var me, out var bike, out var kind, out float yaw, out var foot))
            SendStart(me, bike, kind, yaw, foot, player);
    });

    public void OnShutdown(NetworkRunner runner, ShutdownReason shutdownReason)
    {
        if (!ReferenceEquals(runner, _registered)) return;
        _registered = null;
        Rides.Clear();
        Left.Clear();
    }

    // --- Bytes ----------------------------------------------------------------------------------------------

    private static void Put(byte[] d, int at, uint v) => BitConverter.GetBytes(v).CopyTo(d, at);
    private static void Put(byte[] d, int at, float v) => BitConverter.GetBytes(v).CopyTo(d, at);
    private static void Put(byte[] d, int at, Vector3 v) { Put(d, at, v.x); Put(d, at + 4, v.y); Put(d, at + 8, v.z); }
    private static Vector3 GetV(byte[] a, int at) => new(BitConverter.ToSingle(a, at), BitConverter.ToSingle(a, at + 4), BitConverter.ToSingle(a, at + 8));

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
