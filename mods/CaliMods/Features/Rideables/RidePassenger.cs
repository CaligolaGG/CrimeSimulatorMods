using System.Linq;
using CaliMods.Core;
using UnityEngine;

namespace CaliMods.Features.Rideables;

/// <summary>
/// Passenger seat: tap E on a bike/scooter another player is riding (known from their RideNet Start message) to
/// sit behind them. Only the rider controls it. The passenger's own client keeps its player on the seat: physics
/// off (<c>CharacterMovement</c> disabled, rigidbody kinematic, the Move patch skips it like for the rider) and
/// the player placed behind the rider every frame along the rider's synced heading; same third-person camera,
/// body shown and crouched (bike). Everyone ignores collisions between the two players (RideNet passenger
/// message). E gets off (placed beside the bike); it also ends when the rider gets off or leaves.
/// </summary>
internal sealed partial class RideController
{
    internal static bool Passenger;
    private static uint _paRider;

    /// <summary>A ridden bike in the crosshair whose rider we know (they have the mod), or null.</summary>
    internal static Pickupable LookedAtRidden(FPP_Player player, out uint riderId)
    {
        riderId = 0;
        if (player == null || player.currentDetected == null) return null;
        var p = player.currentDetected.GetComponent<Pickupable>();
        if (p == null || p.assignedItem == null || RideablesFeature.KindOf(p.assignedItem) == RideKind.None) return null;
        try
        {
            if (p.Object == null || !p.Object.IsValid || !p.blockPickup) return null;
            return RideNet.RiderOfBike(p.Object.Id.Raw, out riderId) ? p : null;
        }
        catch { return null; }
    }

    private static void BeginPassenger(FPP_Player player, Pickupable bike, uint riderId)
    {
        _bike = bike;
        _kind = RideablesFeature.KindOf(bike.assignedItem);
        _paRider = riderId;
        _speed = _lean = 0f;
        if (RideNet.TryGetRide(riderId, out _, out float heading, out _)) _heading = heading;

        player.interactUI.StopInteractFill();
        player.interactUI.DestroyPrompts();
        _savedCanInteract = player.canInteract;
        SetPhysics(player, false);
        try { player.ShowOrHideCharacter(show: true); } catch { }
        Passenger = true;
        PosePassenger();
        StartCamera(player);
        RideNet.SendPassenger(player, riderId, true);
        player.ShowMessage("You're the passenger. E: get off  Mouse: look", 3.5f, "good");
        Plugin.Log.LogInfo($"Ride: passenger of player {riderId} on '{bike.assignedItem.itemName}'.");
    }

    private static void PassengerTick(FPP_Player player)
    {
        var rider = RideNet.FindPlayer(_paRider);
        bool riding = RideNet.TryGetRide(_paRider, out _, out float heading, out _);
        bool riderDead;
        try { riderDead = rider == null || rider.isDead; } catch { riderDead = true; }
        if (!riding || riderDead || SafeIsDead(player) || !RideablesFeature.Feature.IsOn()
            || (!player.pauseActive && !player.chatActive && player.rewiredPlayer.GetButtonDown("Interact")))
        {
            StopPassenger(place: true);
            return;
        }
        _heading = heading;
        SetPhysics(player, false); // menus/minigames may re-enable it
        player.canInteract = false;
        player.currentDetected = null;
        if (player.cameraObject.activeSelf) player.cameraObject.SetActive(false);
        if (_camObject != null && !_camObject.activeSelf) _camObject.SetActive(true);
        player.characterHolder.localPosition = Vector3.up * (RiderHeight(_kind) + RideSettings.PassengerExtraHeight);
        PosePassenger();
    }

    /// <summary>Seat: behind the rider along their heading.</summary>
    private static void PosePassenger()
    {
        var player = _player;
        var rider = RideNet.FindPlayer(_paRider);
        if (player == null || rider == null) return;
        var rot = Quaternion.Euler(0f, _heading, 0f);
        float back = _kind == RideKind.Scooter ? RideSettings.PassengerBackScooter : RideSettings.PassengerBackBike;
        Vector3 seat = rider.transform.position - rot * Vector3.forward * back;
        player.transform.SetPositionAndRotation(seat, rot);
        if (player.myRigidbody != null)
        {
            player.myRigidbody.position = seat;
            player.myRigidbody.rotation = rot;
        }
    }

    private static void SetPhysics(FPP_Player player, bool on)
    {
        try
        {
            if (player.characterMovement != null && player.characterMovement.enabled != on) player.characterMovement.enabled = on;
            if (player.myRigidbody != null && player.myRigidbody.isKinematic == on) player.myRigidbody.isKinematic = !on;
        }
        catch { }
    }

    internal static void StopPassenger(bool place)
    {
        if (!Passenger) return;
        Passenger = false;
        var player = _player;
        uint rider = _paRider;
        _paRider = 0;
        if (player == null) { _bike = null; return; }

        SetPhysics(player, true);
        if (place)
        {
            try
            {
                var rot = Quaternion.Euler(0f, _heading, 0f);
                Vector3 from = player.transform.position;
                Vector3 spot = from;
                foreach (var dir in new[] { rot * Vector3.left, rot * Vector3.right, rot * Vector3.back })
                {
                    bool blocked = Physics.RaycastAll(from + Vector3.up * 0.6f, dir, RideSettings.DismountSideOffset + 0.35f, ~0, QueryTriggerInteraction.Ignore)
                        .Any(h => h.collider != null && h.collider.transform.root != player.transform.root
                                  && (_bike == null || !h.collider.transform.IsChildOf(_bike.transform))
                                  && h.collider.GetComponentInParent<FPP_Player>() == null);
                    if (!blocked) { spot = from + dir * RideSettings.DismountSideOffset; break; }
                }
                player.SetPlayerPosition(spot + Vector3.up * 0.1f, new Vector3(0f, _heading, 0f), snapToGroundd: true);
            }
            catch { }
        }
        RideNet.SendPassenger(player, rider, false);
        StopCamera(player);
        try { player.ShowOrHideCharacter(show: false); } catch { }
        player.canInteract = _savedCanInteract || !player.pauseActive;
        player.InteractDelay();
        player.inventory.ActivateCurrentSlot();
        _bike = null;
        Plugin.Log.LogInfo("Ride: passenger got off.");
    }
}
