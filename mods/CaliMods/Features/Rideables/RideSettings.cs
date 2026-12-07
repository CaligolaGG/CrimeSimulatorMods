using System.ComponentModel;
using UnityEngine;

namespace CaliMods.Features.Rideables;

/// <summary>
/// Tuning values for riding bikes and scooters. Change them here and rebuild.
/// The "Default..." values are only the starting values of the settings in the Custom Mods window
/// (Items &amp; abilities → Ridable bikes and scooters); once a player has a config file, the window/config values win.
/// </summary>
internal static class RideSettings
{
    // --- Defaults of the Custom Mods window settings ---

    [Description("Default top speed of bikes (m/s; walking is ~3, running ~6).")]
    public static float DefaultBikeMaxSpeed = 9.45f;

    [Description("Default top speed of scooters (m/s).")]
    public static float DefaultScooterMaxSpeed = 9.4f;

    [Description("Default bike acceleration from standstill (m/s²); it fades out towards top speed.")]
    public static float DefaultAcceleration = 3.5f;

    [Description("Default scooter acceleration (electric motor: much quicker than pedalling).")]
    public static float DefaultScooterAcceleration = 10f;

    // --- Scooter hitting people ---

    [Description("Riding into someone on a scooter kills them (the game's kill damage, like a car hit).")]
    public static bool ScooterKillsNpcs = true;

    [Description("Minimum speed for a deadly hit (m/s).")]
    public static float HitMinSpeed = 2.5f;

    [Description("Durability the scooter loses per person hit (%; it breaks at 100).")]
    public static float ScooterHitWear = 25f;

    [Description("Speed kept after a hit (fraction).")]
    public static float SpeedAfterHit = 0.5f;

    [Description("Hit detection: sphere radius (m) and how far ahead of your feet it is (m).")]
    public static float HitRadius = 0.55f, HitAhead = 0.55f;

    [Description("Default fastest turning rate (deg/s).")]
    public static float DefaultSteerSpeed = 110f;

    // --- Which items can be ridden ---

    [Description("An item is a bike if its name/prefab contains one of these (lowercase).")]
    public static string[] BikeKeywords = { "bike", "bicycle" };

    [Description("An item is a scooter if its name/prefab contains one of these (lowercase).")]
    public static string[] ScooterKeywords = { "scooter" };

    [Description("Never ridable even if a keyword matches (lowercase).")]
    public static string[] ExcludeKeywords = { "freestyler", "usb", "track" };

    // --- Store ---

    [Description("Skill needed to buy them in the store, matched on the skill's id/name; the first skill of that line is used. Exact id: config StoreSkillId (the log lists every skill).")]
    public static string StoreSkillKeyword = "agility";

    [Description("Rotation of the 3D preview in the store (deg).")]
    public static UnityEngine.Vector3 StorePreviewRotation = new(-10f, 120f, 0f);

    [Description("A press of E shorter than this is a tap = get on (s). Holding E still picks it up (1.5 s).")]
    public static float TapSeconds = 0.35f;

    // --- Speed ---

    [Description("Braking with S while rolling forward (m/s²).")]
    public static float BrakeDeceleration = 8f;

    [Description("Rolling resistance with no input, bikes (m/s²).")]
    public static float CoastDeceleration = 0.8f;

    [Description("Slowing with no input on scooters (m/s²): the motor brakes a bit, so it doesn't roll on forever.")]
    public static float CoastDecelerationScooter = 2.5f;

    [Description("Sideways grip limit (m/s²): caps the turn rate at speed (turn rate <= this / speed), keeping fast turns smooth.")]
    public static float MaxLateralAccel = 6f;

    [Description("Air drag: extra slowing = this × speed² (per m).")]
    public static float AirDrag = 0.012f;

    [Description("Default top reverse speed with S once stopped, bikes / scooters (m/s).")]
    public static float DefaultBikeReverseMaxSpeed = 1.8f, DefaultScooterReverseMaxSpeed = 1.8f;

    [Description("Default reverse acceleration, bikes / scooters (m/s²).")]
    public static float DefaultBikeReverseAcceleration = 1.5f, DefaultScooterReverseAcceleration = 1.5f;

    [Description("How much slopes speed you up / slow you down (1 = full gravity along the slope).")]
    public static float SlopeGravity = 0.6f;

    // --- Steering (bicycle model: turn rate = speed / wheelbase × tan(steer angle)) ---

    [Description("Handlebar angle at full A/D at low speed (deg).")]
    public static float MaxSteerAngle = 35f;

    [Description("Handlebar angle at top speed, as a fraction of the low-speed angle.")]
    public static float SteerAtTopSpeed = 0.3f;

    [Description("How fast the handlebar turns towards the input (deg/s) - smooths steering.")]
    public static float SteerRate = 140f;

    [Description("Distance between the wheels (m). Bigger = wider turns.")]
    public static float WheelbaseBike = 1.05f, WheelbaseScooter = 0.8f;

    [Description("Steering in the air (fraction).")]
    public static float AirSteer = 0.3f;

    // --- Lean (physical: atan(speed × turn rate / g)) ---

    [Description("Maximum lean of the bike into turns (deg).")]
    public static float MaxLean = 28f;

    [Description("How quickly the lean follows (higher = snappier).")]
    public static float LeanSmoothing = 6f;

    [Description("Rider lean as a fraction of the bike's lean.")]
    public static float RiderLeanFactor = 0.8f;

    [Description("Space: hop impulse (0 = no hop).")]
    public static float HopImpulse = 3.2f;

    // --- Model and rider ---

    [Description("Bike/scooter shifted forward from your feet (m).")]
    public static float ModelForwardOffset = 0.05f;

    [Description("Front direction of known models: drop prefab name (lowercase) -> yaw (deg) that turns the model's front to its local +Z. 0 = front is +Z, -90 = front is +X, 90 = -X, 180 = -Z. Others are detected automatically.")]
    public static readonly System.Collections.Generic.Dictionary<string, float> KnownFront = new()
    {
        ["mountainbike"] = 0f, // tested: auto-detection picked -90 (loose mesh bounds), rode sideways
        // electricscooter: auto (collider boxes alone gave 180 and 0 on two rides: now uses the highest render parts)
    };

    [Description("Turn the bike around if it's ridden backwards (after the automatic front detection).")]
    public static bool FlipBike = false;

    [Description("Turn the scooter around if it's ridden backwards.")]
    public static bool FlipScooter = false;

    [Description("Rider crouches on bikes (looks like sitting).")]
    public static bool CrouchOnBike = true;

    [Description("Rider raised above the ground (m): on the saddle / on the deck.")]
    public static float RiderHeightBike = 0.25f, RiderHeightScooter = 0.12f;

    [Description("Passenger seat: distance behind the rider (m), bikes / scooters.")]
    public static float PassengerBackBike = 0.5f, PassengerBackScooter = 0.4f;

    [Description("Passenger raised this much more than the rider (m).")]
    public static float PassengerExtraHeight = 0.05f;

    [Description("Distance to your side where it's left when you get off (m).")]
    public static float DismountSideOffset = 0.9f;

    // --- Third-person camera ---

    [Description("Camera distance behind you (m).")]
    public static float CameraDistance = 3.6f;

    [Description("Height of the point the camera orbits around (m above your feet).")]
    public static float CameraHeight = 1.7f;

    [Description("Camera look target offset above your feet (m).")]
    public static float CameraLookHeight = 1.3f;

    [Description("Default camera pitch (deg, down).")]
    public static float CameraPitch = 12f;

    [Description("Mouse pitch limits (deg).")]
    public static float CameraMinPitch = -15f, CameraMaxPitch = 60f;

    [Description("After this many seconds without mouse movement the camera swings back behind you (s).")]
    public static float CameraAutoReturnDelay = 1.2f;

    [Description("How fast it swings back (smoothing time, s).")]
    public static float CameraReturnTime = 0.35f;

    [Description("Extra field of view at top speed (deg).")]
    public static float SpeedFov = 8f;

    public static Vector3 CameraLookOffset = Vector3.zero;
}
