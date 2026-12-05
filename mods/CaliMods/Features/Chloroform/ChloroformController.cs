using CaliMods.Core;
using CaliMods.Core.CustomItems;
using HarmonyLib;
using UnityEngine;

namespace CaliMods.Features.Chloroform;

/// <summary>
/// Local player's chloroform: with it in hand, look at an NPC from behind (within reach) and left click
/// ("Use"). For the hold duration the player is frozen (<c>characterController.pause</c>), the NPC is held by its
/// host (<see cref="ChloroformHold"/>), the bottle is pressed forward in first person with a struggle shake, and
/// other players see the game's networked "doing something" arm layer (<c>tppDoSomethingLayer</c>, used by
/// minigames). Then the NPC is knocked out with <c>RPC_KnockDown(fraction × stun gun, animation)</c> and the
/// bottle takes 100/uses damage (<c>AddDamageToCurrentItem</c>: breaks at 100% with the game's "tool broke").
/// </summary>
[HarmonyPatch]
internal sealed class ChloroformController : MonoBehaviour
{
    private static ChloroformController _instance;

    private FPP_Player _player;
    private GameObject _handModel;
    private NPC _target;
    private float _endTime;
    private int _slotIndex;
    private float _press; // 0 = rest, 1 = pressing
    private bool Busy => _target != null;

    internal static void CreateHost()
    {
        if (_instance != null) return;
        var go = new GameObject("CaliMods_ChloroformController") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<ChloroformController>();
    }

    private void Update() => PatchGuard.Run("Chloroform (update)", Tick);

    private void LateUpdate() => PatchGuard.Run("Chloroform (visuals)", UpdateHandModel);

    private void Tick()
    {
        var wm = WorldManager.Instance;
        var player = wm != null ? wm.localPlayer : null;
        if (player != _player)
        {
            if (Busy) Finish(success: false);
            _player = player;
        }
        if (player == null) return;
        ChloroformNet.EnsureRegistered(player.Runner);

        var def = ChloroformFeature.Def;
        bool holding = ChloroformFeature.Feature.IsOn() && CustomItemRegistry.IsHolding(player.inventory, def);

        if (Busy)
        {
            if (SafeIsDead(player) || _target == null || IsDown(_target))
            {
                Finish(success: false);
                return;
            }
            player.characterController.pause = true; // stay frozen (menus/minigames may unpause)
            if (Time.time >= _endTime)
                Finish(success: true);
            return;
        }

        if (!holding || !CanInput(player) || !player.rewiredPlayer.GetButtonDown("Use"))
            return;

        var npc = TargetNpc(player);
        if (npc == null)
        {
            player.ShowMessage("Get close behind someone first", 2f, "bad");
            return;
        }
        string why = WhyNot(player, npc);
        if (why != null)
        {
            player.ShowMessage(why, 2f, "bad");
            return;
        }
        Begin(player, npc);
    }

    private void Begin(FPP_Player player, NPC npc)
    {
        _target = npc;
        _endTime = Time.time + ChloroformFeature.HoldSeconds.Value;
        _slotIndex = player.inventory.currentItemIndex;
        player.characterController.pause = true;
        try { player.tppDoSomethingLayer = true; } catch { }
        ChloroformNet.RequestHold(npc, ChloroformFeature.HoldSeconds.Value);
    }

    private void Finish(bool success)
    {
        var player = _player;
        var npc = _target;
        _target = null;
        if (player == null) return;
        player.characterController.pause = player.pauseActive || player.minigameActive; // keep paused only if a menu is open
        try { player.tppDoSomethingLayer = false; } catch { }
        if (!success || npc == null) return;

        float knockout = ChloroformFeature.KnockoutPercent.Value / 100f * ChloroformSettings.StunGunKnockout;
        npc.RPC_KnockDown(knockout, ChloroformSettings.KnockoutAnimation);
        UseUpBottle(player);
    }

    /// <summary>Durability: 100/uses damage per use; at 100% the game removes it ("Your tool broke!").</summary>
    private void UseUpBottle(FPP_Player player)
    {
        var inv = player.inventory;
        float damage = 100f / Mathf.Max(1, ChloroformFeature.Uses.Value) + 0.01f;
        if (inv.currentItemIndex == _slotIndex && CustomItemRegistry.IsHolding(inv, ChloroformFeature.Def))
        {
            inv.AddDamageToCurrentItem(damage);
            return;
        }
        // Switched slot meanwhile: damage the bottle's own slot.
        if (_slotIndex < 0 || _slotIndex >= inv.itemSlots.Count) return;
        var slot = inv.itemSlots[_slotIndex];
        if (slot == null || !CustomItemRegistry.Is(slot.assignedItem, ChloroformFeature.Def)) return;
        slot.AddDamage(damage * player.skillManager.toolDamageMulti);
        if (slot.ReturnCurrentDamage() >= 100f)
        {
            slot.RemoveFromSlot();
            player.ShowMessage("Your chloroform is empty", 3f, "bad");
        }
    }

    // --- Conditions ---------------------------------------------------------------------------------------

    private static NPC TargetNpc(FPP_Player player)
    {
        var hitbox = player.currentDetected != null ? player.currentDetected.GetComponent<NPC_Hitbox>() : null;
        return hitbox != null ? hitbox.assignedNPC : null;
    }

    /// <summary>Null if the chloroform can be used on this NPC now, else the reason shown to the player.</summary>
    internal static string WhyNot(FPP_Player player, NPC npc)
    {
        if (IsDown(npc) || !SafeCanGetUp(npc)) return "They're already down";
        if (ChloroformHold.IsHeld(npc)) return "Someone is already holding them";
        Vector3 toPlayer = player.transform.position - npc.transform.position;
        toPlayer.y = 0f;
        if (toPlayer.magnitude > ChloroformSettings.MaxDistance) return "Get closer";
        Vector3 facing = npc.transform.forward;
        facing.y = 0f;
        if (Vector3.Angle(facing, toPlayer) < ChloroformSettings.MinAngleFromFacing) return "Get behind them first";
        return null;
    }

    private static bool CanInput(FPP_Player p) =>
        !p.pauseActive && !p.minigameActive && !SafeIsDead(p) && !p.drivingCar && !p.chatActive
        && Cursor.lockState == CursorLockMode.Locked && !p.characterController.pause
        && (p.radialMenuManager == null || !p.radialMenuManager.anyMenuActive);

    private static bool IsDown(NPC npc)
    {
        try { return npc == null || npc.knockedDown || npc.isTiedUp || npc.health <= 0f; }
        catch { return true; }
    }

    private static bool SafeCanGetUp(NPC npc)
    {
        try { return npc.canGetUp; } catch { return false; }
    }

    private static bool SafeIsDead(FPP_Player p)
    {
        try { return p.isDead; } catch { return false; }
    }

    // --- First-person "animation" -------------------------------------------------------------------------

    private void UpdateHandModel()
    {
        var player = _player;
        bool show = player != null && !SafeIsDead(player) && ChloroformFeature.Feature.IsOn()
                    && (Busy || CustomItemRegistry.IsHolding(player.inventory, ChloroformFeature.Def));
        if (!show)
        {
            if (_handModel != null)
            {
                if (player == null) { Destroy(_handModel); _handModel = null; }
                else _handModel.SetActive(false);
            }
            _press = 0f;
            return;
        }
        if (_handModel == null)
        {
            int layer = player.weaponManager != null && player.weaponManager.currentWeapon != null
                ? player.weaponManager.currentWeapon.gameObject.layer : player.cameraTransform.gameObject.layer;
            _handModel = ChloroformVisuals.BuildModel(player.cameraTransform);
            ItemArt.SetLayer(_handModel, layer);
        }
        if (!_handModel.activeSelf) _handModel.SetActive(true);

        float speed = 1f / Mathf.Max(0.01f, ChloroformSettings.HandMoveSeconds);
        _press = Mathf.MoveTowards(_press, Busy ? 1f : 0f, Time.deltaTime * speed);
        float t = Mathf.SmoothStep(0f, 1f, _press);
        var pos = Vector3.Lerp(ChloroformSettings.HandRestOffset, ChloroformSettings.HandPressOffset, t);
        if (Busy)
        {
            float s = ChloroformSettings.StruggleShake * t;
            pos += new Vector3(Mathf.PerlinNoise(Time.time * 9f, 0f) - 0.5f, Mathf.PerlinNoise(0f, Time.time * 11f) - 0.5f, 0f) * (2f * s);
        }
        _handModel.transform.localPosition = pos;
        _handModel.transform.localRotation = Quaternion.Slerp(
            Quaternion.Euler(ChloroformSettings.HandRestRotation), Quaternion.Euler(ChloroformSettings.HandPressRotation), t);
        ItemArt.SetSize(_handModel.transform, ChloroformSettings.HandModelScale);
    }

    // --- Prompt: "[Use] Use chloroform" when looking at an NPC from behind with the bottle in hand ----------

    [HarmonyPostfix, HarmonyPatch(typeof(FPP_Player), nameof(FPP_Player.InteractSensorDetected))]
    private static void AfterInteractSensorDetected(FPP_Player __instance) => PatchGuard.Run("Chloroform (prompt)", () =>
    {
        if (!ChloroformFeature.Feature.IsOn() || __instance != WorldManager.Instance?.localPlayer || __instance.currentDetected == null)
            return;
        if (!CustomItemRegistry.IsHolding(__instance.inventory, ChloroformFeature.Def))
            return;
        var hitbox = __instance.currentDetected.GetComponent<NPC_Hitbox>();
        if (hitbox == null || hitbox.assignedNPC == null || WhyNot(__instance, hitbox.assignedNPC) != null)
            return;
        __instance.interactUI.SpawnPrompt(__instance.interactUI.GetAndReturnKey("Use"), "Use chloroform");
    });
}
