using System.Collections.Generic;
using System.Linq;
using CaliMods.Core;
using ECM.Controllers;
using Fusion;
using HarmonyLib;
using UnityEngine;

namespace CaliMods.Features.Rideables;

/// <summary>
/// Riding bikes and scooters (local player), third person.
/// <para>Getting on: a short tap of E on a ridable pickup requests state authority over the bike's
/// NetworkObject (like the game does for cars, <c>RequestStateAuthority</c>); once granted, the bike is made
/// kinematic, marked <c>blockPickup</c> (nobody else can take it) and its collisions with the player are ignored.
/// The real networked bike then follows the rider every frame, so every player sees it move.</para>
/// <para>Driving: <c>BaseCharacterController.Move</c> (FixedUpdate) is replaced by <see cref="DriveStep"/>:
/// speed from W/S (acceleration fading towards top speed, braking, reverse, rolling resistance + air drag, slope
/// gravity) and a bicycle steering model (smoothed handlebar angle, turn rate = speed / wheelbase × tan(angle),
/// less angle at speed); the bike leans by the physical lean angle atan(v·ω/g) and follows the ground normal.
/// Moves through <c>CharacterMovement.Move</c>, so ground, slopes, gravity and walls behave as for walking.</para>
/// <para>Camera: the game's car camera object (<c>CarManager.carCamera</c>, its SCC_Camera script disabled) is
/// driven as a chase camera (mouse orbit, swings back behind after a delay, collision, FOV with speed); the
/// first-person camera object is off and mouse look (<c>RotateView</c>) skipped. The body is shown
/// (<c>ShowOrHideCharacter(true)</c>), idle/crouched (movement flags cleared in <c>CheckMovementDirection</c>),
/// raised to the saddle/deck and leaning with the bike.</para>
/// <para>Getting off: E. The bike is left standing beside the rider (kinematic, upright on the ground).</para>
/// </summary>
internal sealed partial class RideController : MonoBehaviour
{
    private static RideController _instance;

    internal static bool Riding;
    private static FPP_Player _player;
    private static Pickupable _bike;
    private static RideKind _kind;
    private static float _heading, _speed, _steerAngle, _yawRate, _lean;
    private static Vector3 _groundNormal = Vector3.up;

    // Bike geometry (in the bike's local, unscaled space).
    private static float _alignYaw;
    private static Vector3 _localFoot;
    private static readonly List<(Collider, Collider)> IgnoredPairs = new();

    // Camera.
    private static GameObject _camObject;
    private static Camera _cam;
    private static UnityEngine.Behaviour _sccCamera;
    private static bool _ownCamera;
    private static float _camYaw, _camPitch, _camDist, _lastMouse, _yawVel, _pitchVel, _distVel, _baseFov;

    private static bool _savedCanInteract;

    private Pickupable _pressTarget;
    private float _pressTime;
    private Pickupable _pending;
    private float _pendingUntil;

    internal static void CreateHost()
    {
        if (_instance != null) return;
        var go = new GameObject("CaliMods_RideController") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<RideController>();
    }

    internal static bool IsRider(BaseCharacterController c) =>
        (Riding || Passenger) && _player != null && c != null && ReferenceEquals(c, _player.characterController);

    /// <summary>Local player riding (driver or passenger): rider pose, no walking anim.</summary>
    internal static bool IsRider(FPP_Player p) => (Riding || Passenger) && p != null && ReferenceEquals(p, _player);

    internal static RideKind Kind => _kind;

    internal static float RiderHeight(RideKind kind) => kind == RideKind.Bike ? RideSettings.RiderHeightBike : RideSettings.RiderHeightScooter;

    /// <summary>For late joiners: what we're riding now (false if not riding).</summary>
    internal static bool CurrentRide(out FPP_Player player, out Pickupable bike, out RideKind kind, out float alignYaw, out Vector3 localFoot)
    {
        player = _player; bike = _bike; kind = _kind; alignYaw = _alignYaw; localFoot = _localFoot;
        return Riding && BikeValid();
    }

    private void Update() => PatchGuard.Run("Ride (update)", Tick);

    private void LateUpdate() => PatchGuard.Run("Ride (pose/camera)", () =>
    {
        RideNet.UpdateRemote();
        if (Passenger)
        {
            PosePassenger();
            UpdateCamera();
            return;
        }
        if (!Riding) return;
        PoseBike();
        UpdateCamera();
    });

    private void Tick()
    {
        var wm = WorldManager.Instance;
        var player = wm != null ? wm.localPlayer : null;
        if (player != _player)
        {
            if (Riding) StopRiding(place: false);
            if (Passenger) StopPassenger(place: false);
            _player = player;
        }
        if (player == null) return;
        RideNet.EnsureRegistered(player.Runner);

        if (Riding)
        {
            if (!BikeValid() || SafeIsDead(player) || player.drivingCar)
            {
                StopRiding(place: BikeValid());
                return;
            }
            if (!RideablesFeature.Feature.IsOn() || (!player.pauseActive && !player.chatActive && player.rewiredPlayer.GetButtonDown("Interact")))
            {
                StopRiding(place: true);
                return;
            }
            if (RideSettings.HopImpulse > 0f && !player.pauseActive && !player.chatActive
                && player.rewiredPlayer.GetButtonDown("Jump") && player.characterMovement.isGrounded)
            {
                player.characterMovement.ApplyVerticalImpulse(RideSettings.HopImpulse);
                player.characterMovement.DisableGrounding();
            }
            AfterHits(player);
            if (!Riding) return;
            player.canInteract = false;     // no item use / pickups while riding
            player.currentDetected = null;
            if (player.cameraObject.activeSelf) player.cameraObject.SetActive(false);
            if (_camObject != null && !_camObject.activeSelf) _camObject.SetActive(true);
            try { player.characterOriRotation = new Vector3(0f, -_lean * RideSettings.RiderLeanFactor, 0f); } catch { }
            player.characterHolder.localPosition = Vector3.up * RiderHeight(_kind);
            RideNet.SendPose(player, _heading, _lean, _groundNormal);
            return;
        }

        if (Passenger)
        {
            PassengerTick(player);
            return;
        }

        if (_pending != null)
        {
            if (!_pending || _pending.Object == null || !_pending.Object.IsValid) _pending = null;
            else if (_pending.HasStateAuthority)
            {
                var bike = _pending;
                _pending = null;
                BeginRide(player, bike);
                return;
            }
            else if (Time.time > _pendingUntil)
            {
                _pending = null;
                player.ShowMessage("Couldn't get on (someone else has it)", 2.5f, "bad");
            }
        }

        if (!RideablesFeature.Feature.IsOn() || SafeIsCarrying(player.weaponManager)) { _pressTarget = null; return; }
        var target = LookedAtRideable(player) ?? LookedAtRidden(player, out _);
        if (player.rewiredPlayer.GetButtonDown("Interact") && target != null && CanInput(player))
        {
            _pressTarget = target;
            _pressTime = Time.time;
        }
        if (_pressTarget != null && player.rewiredPlayer.GetButtonUp("Interact"))
        {
            if (Time.time - _pressTime <= RideSettings.TapSeconds && target == _pressTarget && CanInput(player))
            {
                if (LookedAtRidden(player, out uint riderId) == target) BeginPassenger(player, target, riderId);
                else RequestRide(player, target);
            }
            _pressTarget = null;
        }
    }

    internal static Pickupable LookedAtRideable(FPP_Player player)
    {
        if (player == null || player.currentDetected == null) return null;
        var p = player.currentDetected.GetComponent<Pickupable>();
        if (p == null || p.assignedItem == null || RideablesFeature.KindOf(p.assignedItem) == RideKind.None) return null;
        try
        {
            if (p.Object == null || !p.Object.IsValid || p.blockPickup) return null;
        }
        catch { return null; }
        return p;
    }

    private static bool BikeValid()
    {
        try { return _bike != null && _bike.Object != null && _bike.Object.IsValid && _bike.HasStateAuthority; }
        catch { return false; }
    }

    // --- Getting on -----------------------------------------------------------------------------------------

    private void RequestRide(FPP_Player player, Pickupable bike)
    {
        player.interactUI.StopInteractFill();
        if (!bike.HasStateAuthority) bike.Object.RequestStateAuthority();
        _pending = bike;
        _pendingUntil = Time.time + 2.5f;
    }

    private static void BeginRide(FPP_Player player, Pickupable bike)
    {
        _bike = bike;
        _kind = RideablesFeature.KindOf(bike.assignedItem);
        _speed = _steerAngle = _yawRate = _lean = 0f;
        _groundNormal = Vector3.up;
        MeasureBike(bike);

        bike.blockPickup = true;
        bike.RPC_SetToKinematic(true);
        IgnoreCollisions(player, bike, true);
        SetBikeColliders(bike, false);

        // Face the way the bike points, and stand where it stands.
        Vector3 front = bike.transform.rotation * (Quaternion.Inverse(Quaternion.Euler(0f, _alignYaw, 0f)) * Vector3.forward);
        front.y = 0f;
        _heading = front.sqrMagnitude > 0.01f ? Quaternion.LookRotation(front).eulerAngles.y : player.transform.eulerAngles.y;
        Vector3 feet = bike.transform.TransformPoint(_localFoot);
        player.SetPlayerPosition(feet + Vector3.up * 0.05f, new Vector3(0f, _heading, 0f), snapToGroundd: true);

        _savedCanInteract = player.canInteract;
        player.interactUI.DestroyPrompts();
        try { player.ShowOrHideCharacter(show: true); } catch { }
        StartCamera(player);
        Riding = true;
        player.ShowMessage("W: go  S: brake/reverse  A/D: steer  Space: hop  E: get off  Mouse: look", 4f, "good");
        Plugin.Log.LogInfo($"Ride: riding '{bike.assignedItem.itemName}' ({_kind}).");
        RideNet.SendStart(player, bike, _kind, _alignYaw, _localFoot);
    }

    // --- Getting off ----------------------------------------------------------------------------------------

    internal static void StopRiding(bool place)
    {
        if (!Riding) return;
        Riding = false;
        var player = _player;
        var bike = _bike;
        _bike = null;
        _speed = 0f;

        if (place && bike != null)
        {
            try { PlaceBesidePlayer(player, bike); } catch (System.Exception e) { Plugin.Log.LogWarning($"Ride: couldn't place the bike: {e.Message}"); }
        }
        RideNet.SendStop(player, bike);
        try { if (bike != null && bike.Object != null && bike.Object.IsValid && bike.HasStateAuthority) bike.blockPickup = false; } catch { }
        if (bike != null) SetBikeColliders(bike, true);
        if (player != null && bike != null) IgnoreCollisions(player, bike, false);
        IgnoredPairs.Clear();
        StopCamera(player);

        if (player != null)
        {
            try { player.ShowOrHideCharacter(show: false); } catch { }
            player.canInteract = _savedCanInteract || !player.pauseActive;
            player.InteractDelay();
            player.inventory.ActivateCurrentSlot();
        }
        Plugin.Log.LogInfo("Ride: got off.");
    }

    private static void PlaceBesidePlayer(FPP_Player player, Pickupable bike)
    {
        var headingRot = Quaternion.Euler(0f, _heading, 0f);
        Vector3 feet = player.transform.position;
        float d = RideSettings.DismountSideOffset;
        Vector3 spot = feet;
        foreach (var dir in new[] { headingRot * Vector3.right, headingRot * Vector3.left, headingRot * Vector3.back })
        {
            if (!Blocked(player, bike, feet + Vector3.up * 0.6f, dir, d + 0.35f)) { spot = feet + dir * d; break; }
        }
        // Onto the ground below that spot.
        Vector3 normal = Vector3.up;
        foreach (var h in Physics.RaycastAll(spot + Vector3.up * 1.2f, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
        {
            if (IsOurs(player, bike, h.collider)) continue;
            spot = h.point;
            normal = Vector3.Slerp(Vector3.up, h.normal, 0.5f);
            break;
        }
        var baseRot = Quaternion.LookRotation(Vector3.ProjectOnPlane(headingRot * Vector3.forward, normal).normalized, normal);
        var rot = baseRot * Quaternion.Euler(0f, _alignYaw, 0f);
        var pos = spot - rot * Vector3.Scale(_localFoot, bike.transform.lossyScale) + normal * 0.01f;
        SetBikeTransform(bike, pos, rot);
    }

    private static bool Blocked(FPP_Player player, Pickupable bike, Vector3 origin, Vector3 dir, float dist) =>
        Physics.RaycastAll(origin, dir, dist, ~0, QueryTriggerInteraction.Ignore).Any(h => !IsOurs(player, bike, h.collider));

    private static bool IsOurs(FPP_Player player, Pickupable bike, Collider c) =>
        c == null || c.transform.root == player.transform.root || (bike != null && c.transform.IsChildOf(bike.transform));

    // --- Driving (FixedUpdate, from the Move patch) ---------------------------------------------------------

    internal static void DriveStep(BaseCharacterController c)
    {
        var m = c.movement;
        float dt = Time.deltaTime;
        float throttle = Mathf.Clamp(c.moveDirection.z, -1f, 1f);
        float steerIn = Mathf.Clamp(c.moveDirection.x, -1f, 1f);
        float max = RideablesFeature.MaxSpeed(_kind);
        float accel = RideablesFeature.AccelerationFor(_kind);
        bool grounded = m.isGrounded;
        var dir = Quaternion.Euler(0f, _heading, 0f) * Vector3.forward;

        // Hit something: don't keep a speed we couldn't actually reach.
        float measured = Vector3.Dot(m.velocity, dir);
        if (_speed > 0f) _speed = Mathf.Min(_speed, Mathf.Max(0f, measured) + 0.8f);
        else if (_speed < 0f) _speed = Mathf.Max(_speed, Mathf.Min(0f, measured) - 0.8f);

        if (grounded)
        {
            if (throttle > 0.1f)
            {
                if (_speed < 0f) _speed += throttle * RideSettings.BrakeDeceleration * dt;
                else
                {
                    float fade = 1f - Mathf.Clamp01(_speed / max) * Mathf.Clamp01(_speed / max);
                    _speed += throttle * accel * Mathf.Max(0.12f, fade) * dt; // strong start, tapering off
                }
            }
            else if (throttle < -0.1f)
            {
                if (_speed > 0.05f) _speed = Mathf.Max(0f, _speed + throttle * RideSettings.BrakeDeceleration * dt);
                else _speed += throttle * RideablesFeature.ReverseAccelerationFor(_kind) * dt;
            }
            // Rolling resistance + air drag (always), slope gravity.
            float coast = _kind == RideKind.Scooter ? RideSettings.CoastDecelerationScooter : RideSettings.CoastDeceleration;
            float drag = (throttle > 0.1f ? 0f : coast) + RideSettings.AirDrag * _speed * _speed;
            _speed = Mathf.MoveTowards(_speed, 0f, drag * dt);
            var along = Vector3.ProjectOnPlane(dir, m.groundNormal).normalized;
            _speed -= Physics.gravity.magnitude * along.y * RideSettings.SlopeGravity * dt;
        }
        _speed = Mathf.Clamp(_speed, -RideablesFeature.ReverseMaxSpeed(_kind), max * 1.15f);

        // Bicycle steering: handlebar angle (smoothed, smaller at speed) -> turn rate = v / wheelbase * tan(angle).
        float abs = Mathf.Abs(_speed);
        float maxAngle = RideSettings.MaxSteerAngle * Mathf.Lerp(1f, RideSettings.SteerAtTopSpeed, Mathf.Clamp01(abs / max));
        _steerAngle = Mathf.MoveTowards(_steerAngle, steerIn * maxAngle, RideSettings.SteerRate * dt);
        float wheelbase = _kind == RideKind.Scooter ? RideSettings.WheelbaseScooter : RideSettings.WheelbaseBike;
        float yawRate = _speed / wheelbase * Mathf.Tan(_steerAngle * Mathf.Deg2Rad) * Mathf.Rad2Deg;
        // Cap the turn rate by the setting and by sideways grip (v * omega <= MaxLateralAccel), so fast turns stay smooth.
        float maxRate = Mathf.Min(RideablesFeature.SteerSpeed.Value,
                                  RideSettings.MaxLateralAccel / Mathf.Max(0.5f, abs) * Mathf.Rad2Deg);
        yawRate = Mathf.Clamp(yawRate, -maxRate, maxRate) * (grounded ? 1f : RideSettings.AirSteer);
        _yawRate = yawRate;
        _heading = Mathf.Repeat(_heading + yawRate * dt, 360f);

        // Physical lean into the turn: tan(lean) = v * omega / g.
        float leanTarget = Mathf.Atan(abs * Mathf.Abs(yawRate * Mathf.Deg2Rad) / Physics.gravity.magnitude) * Mathf.Rad2Deg * Mathf.Sign(yawRate) * Mathf.Sign(_speed == 0f ? 1f : _speed);
        leanTarget = Mathf.Clamp(leanTarget, -RideSettings.MaxLean, RideSettings.MaxLean);
        _lean = Mathf.Lerp(_lean, leanTarget, 1f - Mathf.Exp(-RideSettings.LeanSmoothing * dt));

        if (grounded) _groundNormal = Vector3.Slerp(_groundNormal, m.groundNormal, 1f - Mathf.Exp(-10f * dt));
        else _groundNormal = Vector3.Slerp(_groundNormal, Vector3.up, 1f - Mathf.Exp(-3f * dt));

        if (_kind == RideKind.Scooter && RideSettings.ScooterKillsNpcs && abs >= RideSettings.HitMinSpeed)
            CheckHits(m.transform.position, Quaternion.Euler(0f, _heading, 0f) * Vector3.forward * Mathf.Sign(_speed));

        m.rotation = Quaternion.Euler(0f, _heading, 0f); // the body faces the way the bike goes
        dir = Quaternion.Euler(0f, _heading, 0f) * Vector3.forward;
        m.Move(dir * _speed, abs + 0.01f, 40f, 40f, 8f, 8f);
        c.isMoving = abs > 0.05f;
    }

    // --- Scooter hits ---------------------------------------------------------------------------------------

    private static readonly Dictionary<NPC, float> RecentHits = new();
    private static bool _broken;
    private static float _wearMessage = -1f;

    /// <summary>
    /// Riding a scooter into someone: anyone (NPC hitbox) inside a small sphere just ahead is killed with the
    /// game's damage call (<c>NPC.RPC_DealDamage(999, crit, kill: true)</c>, runs on the NPC's authority like a
    /// car hit), you slow down, and the scooter takes <see cref="RideSettings.ScooterHitWear"/>% damage
    /// (<c>Pickupable.RPC_SetDamage</c>; we own it). At 100% it breaks (handled in Update).
    /// </summary>
    private static void CheckHits(Vector3 feet, Vector3 dir)
    {
        Vector3 centre = feet + Vector3.up * 0.9f + dir * RideSettings.HitAhead;
        var hit = new HashSet<NPC>();
        foreach (var col in Physics.OverlapSphere(centre, RideSettings.HitRadius, ~0, QueryTriggerInteraction.Collide))
        {
            var npc = col.GetComponent<NPC_Hitbox>()?.assignedNPC ?? col.GetComponentInParent<NPC>();
            if (npc == null || hit.Contains(npc)) continue;
            if (RecentHits.TryGetValue(npc, out float t) && Time.time - t < 2f) continue;
            try { if (npc.knockedDown || npc.health <= 0f) continue; } catch { continue; }
            hit.Add(npc);
        }
        foreach (var npc in hit)
        {
            RecentHits[npc] = Time.time;
            npc.RPC_DealDamage(999f, true, true);
            _speed *= RideSettings.SpeedAfterHit;
            Plugin.Log.LogInfo($"Ride: scooter hit '{npc.name}'.");
            WearScooter();
        }
    }

    private static void WearScooter()
    {
        if (!BikeValid()) return;
        RequestItemHighlight.RequestTracker.TryGetDamage(_bike, out float dmg);
        dmg += RideSettings.ScooterHitWear;
        if (dmg >= 100f) { _broken = true; return; }
        _bike.RPC_SetDamage(dmg);
        _wearMessage = dmg;
    }

    /// <summary>Update-side effects of hits (messages, breaking), kept out of FixedUpdate.</summary>
    private static void AfterHits(FPP_Player player)
    {
        if (_wearMessage >= 0f)
        {
            player.ShowMessage($"Scooter damaged ({_wearMessage:0}%)", 2.5f, "bad");
            _wearMessage = -1f;
        }
        if (!_broken) return;
        _broken = false;
        var bike = _bike;
        StopRiding(place: false);
        try { if (bike != null && bike.Object != null && bike.Object.IsValid) bike.RPC_Destroy(false, false); } catch { }
        try { player.sfxSource.PlayOneShot(player.inventory.toolBreakClip, 0.75f); } catch { }
        player.ShowMessage("Your scooter broke!", 3f, "bad");
    }

    // --- Bike pose ------------------------------------------------------------------------------------------

    private static void PoseBike()
    {
        if (!BikeValid() || _player == null) return;
        ComputePose(_player.transform.position, _heading, _lean, _groundNormal, _alignYaw, _localFoot, _bike.transform.lossyScale, out var pos, out var rot);
        SetBikeTransform(_bike, pos, rot);
    }

    /// <summary>Bike pose under a rider standing at <paramref name="riderFeet"/> (shared with other clients' copies, see RideNet).</summary>
    internal static void ComputePose(Vector3 riderFeet, float heading, float lean, Vector3 groundNormal, float alignYaw, Vector3 localFoot,
                                     Vector3 lossyScale, out Vector3 pos, out Quaternion rot)
    {
        var headingFwd = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
        var fwdOnGround = Vector3.ProjectOnPlane(headingFwd, groundNormal);
        if (fwdOnGround.sqrMagnitude < 0.001f) fwdOnGround = headingFwd;
        var baseRot = Quaternion.LookRotation(fwdOnGround.normalized, groundNormal);
        rot = baseRot * Quaternion.Euler(0f, 0f, -lean) * Quaternion.Euler(0f, alignYaw, 0f);
        Vector3 feet = riderFeet + baseRot * (Vector3.forward * RideSettings.ModelForwardOffset);
        pos = feet - rot * Vector3.Scale(localFoot, lossyScale);
    }

    internal static void SetBikeTransform(Pickupable bike, Vector3 pos, Quaternion rot)
    {
        bike.transform.SetPositionAndRotation(pos, rot);
        var rb = bike.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.position = pos;
            rb.rotation = rot;
            if (!rb.isKinematic) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
        }
    }

    /// <summary>
    /// Bike footprint in its local space: bottom-centre point and the yaw that turns its front to +Z.
    /// Shape from its solid colliders (tight boxes; render-mesh bounds turned out loose: the mountain bike's
    /// measured 1.9 m tall), falling back to meshes. Bottom = the ground under it when it's resting there.
    /// Yaw: <see cref="RideSettings.KnownFront"/> for known prefabs, else long axis + "front = end with the
    /// highest part"; <c>Flip*</c> settings turn it around.
    /// </summary>
    private static void MeasureBike(Pickupable bike)
    {
        var toLocal = bike.transform.worldToLocalMatrix;
        var points = new List<Vector3>();
        string source = "colliders";
        foreach (var col in bike.GetComponentsInChildren<Collider>(true))
        {
            if (col == null || col.isTrigger) continue;
            var mtx = toLocal * col.transform.localToWorldMatrix;
            Vector3 c, size;
            switch (col)
            {
                case BoxCollider box: c = box.center; size = box.size; break;
                case SphereCollider sph: c = sph.center; size = Vector3.one * sph.radius * 2f; break;
                case CapsuleCollider cap:
                    c = cap.center;
                    size = Vector3.one * cap.radius * 2f;
                    size[cap.direction] = Mathf.Max(cap.height, cap.radius * 2f);
                    break;
                case MeshCollider mc when mc.sharedMesh != null: c = mc.sharedMesh.bounds.center; size = mc.sharedMesh.bounds.size; break;
                default: continue;
            }
            AddBox(points, mtx, c, size * 0.5f);
        }
        if (points.Count == 0)
        {
            source = "meshes";
            foreach (var r in bike.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.StartsWith("CaliMods")) continue;
                Mesh mesh = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null) continue;
                AddBox(points, toLocal * r.transform.localToWorldMatrix, mesh.bounds.center, mesh.bounds.extents);
            }
        }
        if (points.Count == 0)
        {
            _alignYaw = 0f;
            _localFoot = Vector3.zero;
            return;
        }
        var bounds = new Bounds(points[0], Vector3.zero);
        foreach (var p in points) bounds.Encapsulate(p);

        // Bottom: the ground right under it if it's resting there (colliders can be loose too).
        float bottom = bounds.min.y;
        Vector3 centreWorld = bike.transform.TransformPoint(bounds.center);
        foreach (var h in Physics.RaycastAll(centreWorld + Vector3.up * 0.5f, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
        {
            if (h.collider == null || h.collider.transform.IsChildOf(bike.transform)) continue;
            if (_player != null && h.collider.transform.root == _player.transform.root) continue;
            float groundLocal = bike.transform.InverseTransformPoint(h.point).y;
            if (Mathf.Abs(groundLocal - bounds.min.y) < 0.6f) bottom = groundLocal;
            break;
        }

        string prefab = bike.assignedItem != null && bike.assignedItem.itemDropPrefab != null ? bike.assignedItem.itemDropPrefab.name.ToLowerInvariant() : "";
        bool known = RideSettings.KnownFront.TryGetValue(prefab, out float yaw);
        bool alongX = bounds.size.x > bounds.size.z;
        string how = "known";
        if (!known)
        {
            // Front = the end where the highest visible parts are (handlebar, mirrors, steering column). Uses the
            // render meshes, one box per part: collider boxes are symmetric, which made the guess flip between
            // rides (the scooter went backwards). Too close to call -> +Z, always the same.
            float frontSide = FrontSide(bike, toLocal, bounds.center, alongX);
            yaw = alongX ? -90f : 0f;
            float margin = 0.04f * Mathf.Max(bounds.size.x, bounds.size.z);
            if (frontSide < -margin) yaw += 180f;
            how = Mathf.Abs(frontSide) < margin ? $"auto, uncertain ({frontSide:0.00})" : $"auto ({frontSide:0.00})";
        }
        if (_kind == RideKind.Bike ? RideSettings.FlipBike : RideSettings.FlipScooter) yaw += 180f;
        _alignYaw = yaw;
        _localFoot = new Vector3(bounds.center.x, bottom, bounds.center.z);
        Plugin.Log.LogInfo($"Ride: '{prefab}' shape from {source}: local size {bounds.size}, centre {bounds.center}, bottom {bottom:0.00} " +
                           $"(bounds min {bounds.min.y:0.00}), scale {bike.transform.lossyScale}, align yaw {yaw} ({how}, long axis {(alongX ? "X" : "Z")}).");
    }

    /// <summary>Signed position along the long axis of the parts whose top is in the highest 12% (render meshes).</summary>
    private static float FrontSide(Pickupable bike, Matrix4x4 toLocal, Vector3 centre, bool alongX)
    {
        var parts = new List<(float Top, float Along)>();
        foreach (var r in bike.GetComponentsInChildren<Renderer>(true))
        {
            if (r.name.StartsWith("CaliMods")) continue;
            Mesh mesh = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null) continue;
            var box = new List<Vector3>();
            AddBox(box, toLocal * r.transform.localToWorldMatrix, mesh.bounds.center, mesh.bounds.extents);
            var b = new Bounds(box[0], Vector3.zero);
            foreach (var p in box) b.Encapsulate(p);
            parts.Add((b.max.y, alongX ? b.center.x - centre.x : b.center.z - centre.z));
        }
        if (parts.Count == 0) return 0f;
        float top = parts.Max(p => p.Top), bottom = parts.Min(p => p.Top);
        float cut = top - Mathf.Max(0.05f, (top - bottom) * 0.12f);
        return parts.Where(p => p.Top >= cut).Average(p => p.Along);
    }

    private static void AddBox(List<Vector3> points, Matrix4x4 mtx, Vector3 centre, Vector3 extents)
    {
        for (int i = 0; i < 8; i++)
            points.Add(mtx.MultiplyPoint3x4(centre + Vector3.Scale(extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
    }

    private static readonly List<Collider> DisabledColliders = new();

    /// <summary>
    /// The ridden vehicle's own colliders are switched off on the rider's client: IgnoreCollision doesn't affect
    /// queries, so the player's ground detection stood on the scooter's 1.2 m collision box, its normal tilted the
    /// scooter, which moved the box: a feedback loop that swung it around with no input.
    /// </summary>
    private static void SetBikeColliders(Pickupable bike, bool on)
    {
        try
        {
            if (!on)
            {
                DisabledColliders.Clear();
                foreach (var c in bike.GetComponentsInChildren<Collider>(true))
                    if (c != null && c.enabled && !c.isTrigger) { c.enabled = false; DisabledColliders.Add(c); }
            }
            else
            {
                foreach (var c in DisabledColliders) if (c != null) c.enabled = true;
                DisabledColliders.Clear();
            }
        }
        catch { }
    }

    private static void IgnoreCollisions(FPP_Player player, Pickupable bike, bool ignore)
    {
        try
        {
            if (ignore)
            {
                IgnoredPairs.Clear();
                var mine = player.GetComponentsInChildren<Collider>(true);
                foreach (var b in bike.GetComponentsInChildren<Collider>(true))
                foreach (var p in mine)
                {
                    if (b == null || p == null) continue;
                    Physics.IgnoreCollision(p, b, true);
                    IgnoredPairs.Add((p, b));
                }
            }
            else
            {
                foreach (var (p, b) in IgnoredPairs)
                    if (p != null && b != null) Physics.IgnoreCollision(p, b, false);
            }
        }
        catch { }
    }

    // --- Third-person camera ---------------------------------------------------------------------------------

    private static void StartCamera(FPP_Player player)
    {
        _baseFov = player.myCamera != null ? player.myCamera.fieldOfView : 70f;
        var car = WorldManager.Instance != null && WorldManager.Instance.carManager != null ? WorldManager.Instance.carManager.carCamera : null;
        if (car != null)
        {
            _sccCamera = car;
            car.enabled = false;              // we drive it
            _camObject = car.gameObject;
            _cam = car.GetComponentInChildren<Camera>(true);
            _ownCamera = false;
        }
        if (_cam == null)
        {
            if (_sccCamera != null) _sccCamera.enabled = true;
            _sccCamera = null;
            _camObject = new GameObject("CaliMods_RideCamera");
            _cam = _camObject.AddComponent<Camera>();
            if (player.myCamera != null) _cam.CopyFrom(player.myCamera);
            _camObject.AddComponent<AudioListener>();
            _ownCamera = true;
        }
        _camYaw = _heading;
        _camPitch = RideSettings.CameraPitch;
        _camDist = RideSettings.CameraDistance;
        _lastMouse = -100f;
        _camObject.SetActive(true);
        player.cameraObject.SetActive(false);
        UpdateCamera();
    }

    private static void StopCamera(FPP_Player player)
    {
        if (_camObject != null)
        {
            if (_ownCamera) Destroy(_camObject);
            else
            {
                if (_cam != null) _cam.fieldOfView = _baseFov;
                _camObject.SetActive(false);
            }
        }
        if (_sccCamera != null) _sccCamera.enabled = true;
        _camObject = null;
        _cam = null;
        _sccCamera = null;
        if (player != null && player.cameraObject != null) player.cameraObject.SetActive(true);
    }

    private static void UpdateCamera()
    {
        if (_cam == null || _player == null) return;
        float sens = 1f;
        try { sens = GameSettings.Instance.gameSettingsData.mouseSensitivity; } catch { }
        float mx = 0f, my = 0f;
        if (!_player.pauseActive && !_player.chatActive)
        {
            mx = _player.rewiredPlayer.GetAxis("Mouse X") * sens;
            my = -_player.rewiredPlayer.GetAxis("Mouse Y") * sens;
        }
        if (Mathf.Abs(mx) > 0.01f || Mathf.Abs(my) > 0.01f)
        {
            _camYaw += mx;
            _camPitch = Mathf.Clamp(_camPitch + my, RideSettings.CameraMinPitch, RideSettings.CameraMaxPitch);
            _lastMouse = Time.time;
        }
        if (Time.time - _lastMouse > RideSettings.CameraAutoReturnDelay)
        {
            // Swing back behind the direction of travel (in front when reversing fast is confusing: keep behind).
            _camYaw = Mathf.SmoothDampAngle(_camYaw, _heading, ref _yawVel, RideSettings.CameraReturnTime);
            _camPitch = Mathf.SmoothDampAngle(_camPitch, RideSettings.CameraPitch, ref _pitchVel, RideSettings.CameraReturnTime * 2f);
        }

        Vector3 feet = _player.transform.position;
        Vector3 pivot = feet + Vector3.up * RideSettings.CameraHeight;
        var rot = Quaternion.Euler(_camPitch, _camYaw, 0f);
        Vector3 back = rot * Vector3.back;
        float want = RideSettings.CameraDistance;
        foreach (var h in Physics.SphereCastAll(pivot, 0.2f, back, want, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
        {
            if (IsOurs(_player, _bike, h.collider)) continue;
            want = Mathf.Max(0.4f, h.distance);
            break;
        }
        // Come closer immediately, move back out smoothly.
        _camDist = want < _camDist ? want : Mathf.SmoothDamp(_camDist, want, ref _distVel, 0.25f);
        _cam.transform.position = pivot + back * _camDist;
        _cam.transform.LookAt(feet + Vector3.up * RideSettings.CameraLookHeight + RideSettings.CameraLookOffset);
        float max = RideablesFeature.MaxSpeed(_kind);
        _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, _baseFov + RideSettings.SpeedFov * Mathf.Clamp01(Mathf.Abs(_speed) / max), Time.deltaTime * 3f);
    }

    // --- Helpers --------------------------------------------------------------------------------------------

    private static bool CanInput(FPP_Player p) =>
        !p.pauseActive && !p.minigameActive && !SafeIsDead(p) && !p.drivingCar && !p.chatActive
        && Cursor.lockState == CursorLockMode.Locked && !p.characterController.pause;

    private static bool SafeIsCarrying(WeaponManager w)
    {
        try { return w != null && w.isCarrying; } catch { return false; }
    }

    private static bool SafeIsDead(FPP_Player p)
    {
        try { return p.isDead; } catch { return false; }
    }
}

/// <summary>Patches of the ride feature (see <see cref="RideController"/>).</summary>
[HarmonyPatch]
internal static class RidePatches
{
    [HarmonyPrefix, HarmonyPatch(typeof(BaseCharacterController), "Move")]
    private static bool BeforeMove(BaseCharacterController __instance)
    {
        if (!RideController.IsRider(__instance)) return true;
        bool handled = false;
        PatchGuard.Run("Ride (drive)", () => { RideController.DriveStep(__instance); handled = true; });
        return !handled;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(BaseCharacterController), "Crouch")]
    private static bool BeforeCrouch(BaseCharacterController __instance) => !RideController.IsRider(__instance);

    /// <summary>The mouse orbits the ride camera instead of turning the body.</summary>
    [HarmonyPrefix, HarmonyPatch(typeof(BaseFirstPersonController), "RotateView")]
    private static bool BeforeRotateView(BaseFirstPersonController __instance) => !RideController.IsRider(__instance);

    /// <summary>Rider pose: no walking animation or sideways body turn; crouched on bikes (networked flags, so everyone sees it).</summary>
    [HarmonyPostfix, HarmonyPatch(typeof(FPP_Player), nameof(FPP_Player.CheckMovementDirection))]
    private static void AfterCheckMovementDirection(FPP_Player __instance)
    {
        if (!RideController.IsRider(__instance)) return;
        PatchGuard.Run("Ride (pose)", () =>
        {
            __instance.currentY = 0f;
            __instance.movingForward = false;
            __instance.movingBackward = false;
            __instance.movingLeft = false;
            __instance.movingRight = false;
            __instance.running = false;
            __instance.crouching = RideController.Kind == RideKind.Bike && RideSettings.CrouchOnBike;
        });
    }

    /// <summary>"[E] Ride" prompt next to the game's hold-to-pick-up prompt.</summary>
    [HarmonyPostfix, HarmonyPatch(typeof(FPP_Player), nameof(FPP_Player.InteractSensorDetected))]
    private static void AfterInteractSensorDetected(FPP_Player __instance) => PatchGuard.Run("Ride (prompt)", () =>
    {
        if (!RideablesFeature.Feature.IsOn() || __instance != WorldManager.Instance?.localPlayer || RideController.Riding || RideController.Passenger) return;
        try { if (__instance.weaponManager.isCarrying) return; } catch { return; }
        if (RideController.LookedAtRideable(__instance) != null)
            __instance.interactUI.SpawnPrompt(__instance.interactUI.GetAndReturnKey("Interact"), "Ride (tap)");
        else if (RideController.LookedAtRidden(__instance, out _) != null)
            __instance.interactUI.SpawnPrompt(__instance.interactUI.GetAndReturnKey("Interact"), "Ride as passenger (tap)");
    });
}
