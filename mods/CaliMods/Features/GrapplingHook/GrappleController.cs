using CaliMods.Core;
using CaliMods.Core.CustomItems;
using ECM.Controllers;
using HarmonyLib;
using UnityEngine;

namespace CaliMods.Features.GrapplingHook;

/// <summary>
/// Local player's hook: firing, hanging, climbing, swinging, letting go; also draws the local rope and the
/// hook model in hand. Lives on a DontDestroyOnLoad host.
/// <para>Hanging works like the game's ladder climbing (kinematic rigidbody, <c>CharacterMovement</c>
/// disabled, transform moved by us, networked <c>climbLadderLayer</c>/<c>climbSpeed</c> for the climbing
/// animation on other clients) but WITHOUT <c>characterController.pause</c>: pausing blocks interactions
/// (FPP_Player's interact checks require !pause) and mouse-look. Instead the controller's
/// <c>Move</c>/<c>Crouch</c> (FixedUpdate) are skipped for the hanging player, so look, interaction prompts,
/// item switching and item use (glass knife minigame...) keep working.</para>
/// <para>Rope model: anchor A, rope length L (shrinks/grows with left/right click). Each frame the hand
/// point gets the WASD offset plus a constant downward pull, is clamped to the sphere |H - A| ≤ L, and the
/// player capsule is moved there with capsule casts (slides along walls).</para>
/// </summary>
internal sealed class GrappleController : MonoBehaviour
{
    // Tuning: GrapplingHookSettings.
    private static float HandHeight => GrapplingHookSettings.HandHeight;
    private static float MinRope => GrapplingHookSettings.MinRopeLength;
    private static float FallSpeed => GrapplingHookSettings.FallSpeed;
    private static float Skin => GrapplingHookSettings.CollisionSkin;

    private static GrappleController _instance;

    private FPP_Player _player;
    private bool _attached;
    private Vector3 _anchor;
    private float _ropeLength;
    private RigidbodyInterpolation _savedInterpolation;
    private GameObject _handModel, _rope, _anchorModel;
    private ItemSlot _usedSlot; // slot of the hook that was fired (worn when letting go)

    internal static FPP_Player HangingPlayer => _instance != null && _instance._attached ? _instance._player : null;
    internal static bool IsAttached => _instance != null && _instance._attached;
    internal static Vector3 Anchor => _instance != null ? _instance._anchor : Vector3.zero;

    internal static void CreateHost()
    {
        if (_instance != null)
            return;
        var go = new GameObject("CaliMods_GrappleController") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<GrappleController>();
    }

    internal static bool IsHanging(BaseCharacterController c) =>
        _instance != null && _instance._attached && _instance._player != null && _instance._player.characterController == c;

    private void Update() => PatchGuard.Run("Grappling hook (update)", Tick);

    private void LateUpdate() => PatchGuard.Run("Grappling hook (visuals)", UpdateVisuals);

    private void Tick()
    {
        var wm = WorldManager.Instance;
        var player = wm != null ? wm.localPlayer : null;
        if (player != _player)
        {
            if (_attached) Detach(restore: _player != null, jump: false);
            _player = player;
        }

        if (player == null)
            return;
        GrappleNet.EnsureRegistered(player.Runner);

        bool enabled = GrapplingHookFeature.Feature.IsOn();
        bool holding = enabled && CustomItemRegistry.IsHolding(player.inventory, GrapplingHookFeature.Def);
        bool dead = SafeIsDead(player);

        if (_attached && (!enabled || dead || player.drivingCar))
        {
            Detach(restore: true, jump: false);
            return;
        }

        bool canInput = !player.pauseActive && !player.minigameActive && !dead && !player.drivingCar
                        && !player.chatActive && Cursor.lockState == CursorLockMode.Locked
                        && (player.radialMenuManager == null || !player.radialMenuManager.anyMenuActive);

        if (!_attached)
        {
            if (holding && canInput && Input.GetMouseButtonDown(0))
                TryFire(player);
            return;
        }

        EnforceHang(player);

        if (canInput && Input.GetMouseButtonDown(2))
        {
            Detach(restore: true, jump: false);
            return;
        }
        if (canInput && player.rewiredPlayer.GetButtonDown("Jump"))
        {
            Detach(restore: true, jump: true);
            return;
        }

        float climb = 0f;
        if (holding && canInput)
        {
            if (Input.GetMouseButton(0)) climb = 1f;
            else if (Input.GetMouseButton(1)) climb = -1f;
        }
        float range = GrapplingHookFeature.Range.Value;
        _ropeLength = Mathf.Clamp(_ropeLength - climb * GrapplingHookFeature.ClimbSpeed.Value * Time.deltaTime, MinRope, range + 1f);
        SetClimbAnimation(player, climb);

        Vector3 move = Vector3.zero;
        if (canInput)
        {
            var cam = player.cameraTransform;
            Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            Vector3 right = Vector3.ProjectOnPlane(cam.right, Vector3.up).normalized;
            float z = player.rewiredPlayer.GetAxisRaw("Movement forward");
            float x = player.rewiredPlayer.GetAxisRaw("Movement sideways");
            move = (fwd * z + right * x) * (GrapplingHookFeature.SwingSpeed.Value * Time.deltaTime);
        }

        Vector3 feet = player.transform.position;
        Vector3 hand = feet + Vector3.up * HandHeight;
        Vector3 target = hand + move + Vector3.down * (FallSpeed * Time.deltaTime);
        Vector3 fromAnchor = target - _anchor;
        if (fromAnchor.magnitude > _ropeLength)
            target = _anchor + fromAnchor.normalized * _ropeLength;

        player.transform.position = MoveWithCollisions(player, feet, target - hand);
    }

    private void TryFire(FPP_Player player)
    {
        var cam = player.cameraTransform;
        float range = GrapplingHookFeature.Range.Value;
        if (!CastFiltered(player, cam.position, cam.forward, range, out var hit))
        {
            player.ShowMessage($"Nothing to hook within {range:0} m", 2f, "bad");
            return;
        }
        if (hit.rigidbody != null && !hit.rigidbody.isKinematic)
        {
            player.ShowMessage("The hook won't hold on that", 2f, "bad");
            return;
        }
        Attach(player, hit.point + hit.normal * 0.03f);
    }

    private void Attach(FPP_Player player, Vector3 anchor)
    {
        _anchor = anchor;
        _ropeLength = Mathf.Max(MinRope, Vector3.Distance(player.transform.position + Vector3.up * HandHeight, anchor));
        var rb = player.myRigidbody;
        _savedInterpolation = rb.interpolation;
        rb.velocity = Vector3.zero;
        _attached = true;
        EnforceHang(player);
        try { player.climbLadderLayer = true; } catch { /* networked: only while spawned */ }
        _usedSlot = player.inventory.itemSlots[player.inventory.currentItemIndex];
        GrappleNet.SendAttach(player, anchor);
    }

    /// <summary>Re-applied every frame: the pause menu, minigames etc. turn physics back on when they close.</summary>
    private static void EnforceHang(FPP_Player player)
    {
        var rb = player.myRigidbody;
        if (!rb.isKinematic) { rb.velocity = Vector3.zero; rb.isKinematic = true; }
        rb.interpolation = RigidbodyInterpolation.None;
        if (player.characterMovement.enabled) player.characterMovement.enabled = false;
    }

    private void Detach(bool restore, bool jump)
    {
        var player = _player;
        _attached = false;
        if (restore && player != null)
        {
            var rb = player.myRigidbody;
            rb.isKinematic = false;
            rb.interpolation = _savedInterpolation;
            player.characterMovement.enabled = true;
            try { player.climbLadderLayer = false; player.climbSpeed = 0f; } catch { }
            if (jump)
            {
                var fwd = Vector3.ProjectOnPlane(player.cameraTransform.forward, Vector3.up).normalized;
                player.characterMovement.ApplyImpulse(Vector3.up * GrapplingHookSettings.JumpUpImpulse + fwd * GrapplingHookSettings.JumpForwardImpulse);
            }
            GrappleNet.SendDetach(player);
            WearHook(player);
        }
        if (_rope != null) Destroy(_rope);
        if (_anchorModel != null) Destroy(_anchorModel);
        _rope = _anchorModel = null;
    }

    /// <summary>
    /// Durability: one use = one shot that held, worn when letting go (so it never breaks mid-climb, even if
    /// another item is in hand meanwhile). Uses the game's tool damage (0-100 per copy, shown as the slot's
    /// fill; repair bench resets it) incl. the tool-damage skill multiplier, and breaks it like the game does.
    /// </summary>
    private void WearHook(FPP_Player player)
    {
        var slot = _usedSlot;
        _usedSlot = null;
        int uses = GrapplingHookFeature.Uses.Value;
        if (uses <= 0 || slot == null || !CustomItemRegistry.Is(slot.assignedItem, GrapplingHookFeature.Def) || slot.damagesPerItem == null || slot.damagesPerItem.Count == 0)
            return;
        var inv = player.inventory;
        if (player.WM != null && player.WM.tutorialJobs != null && player.WM.tutorialJobs.tutorialActive)
            return;
        float multi = player.skillManager != null ? player.skillManager.toolDamageMulti : 1f;
        slot.AddDamage(100f / uses * multi);
        if (slot.ReturnCurrentDamage() < 99.9f)
            return;
        slot.RemoveFromSlot();
        if (inv.itemSlots.IndexOf(slot) == inv.currentItemIndex)
            inv.ActivateCurrentSlot();
        player.ShowMessage("Your grappling hook broke!", 3f, "bad", immediate: true);
        if (inv.toolBreakClip != null)
            player.sfxSource.PlayOneShot(inv.toolBreakClip, 0.75f);
    }

    private static void SetClimbAnimation(FPP_Player player, float climb)
    {
        try
        {
            if (!player.climbLadderLayer) player.climbLadderLayer = true;
            if (!Mathf.Approximately(player.climbSpeed, climb)) player.climbSpeed = climb;
        }
        catch { }
    }

    private static bool SafeIsDead(FPP_Player p)
    {
        try { return p.isDead; } catch { return false; }
    }

    // --- Collision ----------------------------------------------------------------------------------------

    /// <summary>Moves the player's capsule by <paramref name="delta"/>, stopping at and sliding along obstacles.</summary>
    private static Vector3 MoveWithCollisions(FPP_Player player, Vector3 feet, Vector3 delta)
    {
        var pos = feet;
        for (int i = 0; i < 3 && delta.sqrMagnitude > 1e-8f; i++)
        {
            float dist = delta.magnitude;
            Vector3 dir = delta / dist;
            if (!CapsuleCast(player, pos, dir, dist + Skin, out var hit))
            {
                pos += delta;
                break;
            }
            float allowed = Mathf.Max(0f, hit.distance - Skin);
            pos += dir * allowed;
            delta = Vector3.ProjectOnPlane(dir * (dist - allowed), hit.normal); // slide along the surface
        }
        return pos;
    }

    private static bool CapsuleCast(FPP_Player player, Vector3 feet, Vector3 dir, float dist, out RaycastHit best)
    {
        best = default;
        var cap = player.GetComponent<CapsuleCollider>();
        float radius = cap != null ? cap.radius * 0.95f : 0.3f;
        float height = cap != null ? cap.height : 1.75f;
        Vector3 center = cap != null ? player.transform.TransformPoint(cap.center) - player.transform.position + feet
                                     : feet + Vector3.up * (height * 0.5f);
        float half = Mathf.Max(0f, height * 0.5f - radius);
        Vector3 p1 = center + Vector3.up * half, p2 = center - Vector3.up * half;

        bool found = false;
        float bestDist = float.MaxValue;
        foreach (var h in Physics.CapsuleCastAll(p1, p2, radius, dir, dist, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider == null || h.collider.transform.IsChildOf(player.transform)) continue;
            if (h.distance <= 0f && h.point == Vector3.zero) continue; // already overlapping: don't get stuck
            if (h.distance < bestDist) { bestDist = h.distance; best = h; found = true; }
        }
        return found;
    }

    private static bool CastFiltered(FPP_Player player, Vector3 origin, Vector3 dir, float range, out RaycastHit best)
    {
        best = default;
        bool found = false;
        float bestDist = float.MaxValue;
        foreach (var h in Physics.RaycastAll(origin, dir, range, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider == null || h.collider.transform.IsChildOf(player.transform)) continue;
            if (h.distance < bestDist) { bestDist = h.distance; best = h; found = true; }
        }
        return found;
    }

    // --- Visuals ------------------------------------------------------------------------------------------

    private void UpdateVisuals()
    {
        var player = _player;
        bool holding = player != null && GrapplingHookFeature.Feature.IsOn() && CustomItemRegistry.IsHolding(player.inventory, GrapplingHookFeature.Def);

        // Hook in hand (first person, parented to the camera; only while holding it).
        if (holding && !SafeIsDead(player))
        {
            if (_handModel == null)
            {
                int layer = player.weaponManager != null && player.weaponManager.currentWeapon != null
                    ? player.weaponManager.currentWeapon.gameObject.layer : player.cameraTransform.gameObject.layer;
                _handModel = HookVisuals.BuildModel(player.cameraTransform, layer);
                _handModel.transform.localPosition = GrapplingHookSettings.HandModelOffset;
                _handModel.transform.localRotation = Quaternion.Euler(GrapplingHookSettings.HandModelRotation);
            }
            if (!_handModel.activeSelf) _handModel.SetActive(true);
            ItemArt.SetSize(_handModel.transform, _attached ? GrapplingHookSettings.HandModelScaleWhileHanging : GrapplingHookSettings.HandModelScale);
        }
        else if (_handModel != null)
        {
            if (player == null) { Destroy(_handModel); _handModel = null; }
            else _handModel.SetActive(false);
        }

        // Local rope + hook at the anchor.
        if (_attached && player != null)
        {
            if (_rope == null) _rope = HookVisuals.BuildRope();
            if (_anchorModel == null) _anchorModel = HookVisuals.BuildModel(null);
            var cam = player.cameraTransform;
            Vector3 from = holding && _handModel != null
                ? _handModel.transform.position
                : cam.position + cam.right * 0.25f - cam.up * 0.35f + cam.forward * 0.3f;
            HookVisuals.StretchRope(_rope, from, _anchor);
            _anchorModel.transform.position = _anchor;
            ItemArt.SetSize(_anchorModel.transform, GrapplingHookSettings.WorldModelScale);
            var dir = _anchor - from;
            if (dir.sqrMagnitude > 0.0001f)
                _anchorModel.transform.rotation = Quaternion.FromToRotation(Vector3.up, dir.normalized);
        }

        GrappleNet.UpdateRemoteRopes();
    }
}

/// <summary>Skips the character controller's physics movement for the hanging player (look/input still run).</summary>
[HarmonyPatch]
internal static class GrappleMovementPatches
{
    [HarmonyPrefix, HarmonyPatch(typeof(BaseCharacterController), "Move")]
    private static bool BeforeMove(BaseCharacterController __instance) => !GrappleController.IsHanging(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(BaseCharacterController), "Crouch")]
    private static bool BeforeCrouch(BaseCharacterController __instance) => !GrappleController.IsHanging(__instance);
}
