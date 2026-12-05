using System.Collections.Generic;
using HarmonyLib;
using HighlightPlus;
using I2.Loc;
using UnityEngine;

namespace CaliMods.Core.CustomItems;

/// <summary>
/// Inventory / world integration of custom items: names (translation keys), slot conversion (pickup:
/// <c>ItemSlot.AssignItem(item, dmg, prop)</c>; save load: <c>CheckSlots(load)</c> assigns the item before the
/// properties, so a postfix converts), empty hands + no punch while held, tagged pickups shown with the item's
/// model and name.
/// </summary>
[HarmonyPatch]
public static class CustomItemPatches
{
    private static readonly HashSet<int> Decorated = new();

    [HarmonyPrefix, HarmonyPatch(typeof(LocalizationManager), nameof(LocalizationManager.GetTranslation))]
    private static bool BeforeGetTranslation(string Term, ref string __result)
    {
        if (Term == null || !Term.StartsWith("calimods_item_name_")) return true;
        foreach (var def in CustomItemRegistry.All)
        {
            if (Term != def.NameKey) continue;
            __result = def.DisplayName;
            return false;
        }
        return true;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ItemSlot), nameof(ItemSlot.AssignItem))]
    private static void AfterAssignItem(ItemSlot __instance, string customProperty)
    {
        if (CustomItemRegistry.DefForProperty(customProperty) != null)
            PatchGuard.Run("Custom items (slot)", () => CustomItemRegistry.ConvertSlot(__instance));
    }

    [HarmonyPostfix, HarmonyPatch(typeof(PlayerInventory), nameof(PlayerInventory.CheckSlots))]
    private static void AfterCheckSlots(PlayerInventory __instance) =>
        PatchGuard.Run("Custom items (slots)", () => CustomItemRegistry.ConvertSlots(__instance));

    /// <summary>Custom items aren't weapons or loot, so the game would keep the previous hand model: show empty hands.</summary>
    [HarmonyPostfix, HarmonyPatch(typeof(PlayerInventory), nameof(PlayerInventory.ActivateCurrentSlot))]
    private static void AfterActivateCurrentSlot(PlayerInventory __instance) => PatchGuard.Run("Custom items (equip)", () =>
    {
        var def = CustomItemRegistry.HeldDef(__instance);
        if (def != null && def.EmptyHandsAndNoAttack)
            __instance.weaponManager.ActivateHand();
    });

    /// <summary>Left click ("Use") with a custom item in hand is the item's own action, not a punch.</summary>
    [HarmonyPrefix, HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.Inputs))]
    private static bool BeforeWeaponInputs(WeaponManager __instance)
    {
        var def = __instance.inventory != null ? CustomItemRegistry.HeldDef(__instance.inventory) : null;
        return def == null || !def.EmptyHandsAndNoAttack;
    }

    // --- World pickups -------------------------------------------------------------------------------------

    [HarmonyPostfix, HarmonyPatch(typeof(Pickupable), nameof(Pickupable.RPC_SetCustomProperty))]
    private static void AfterSetCustomProperty(Pickupable __instance) =>
        PatchGuard.Run("Custom items (pickup)", () => TryDecorate(__instance));

    /// <summary>Hides the base item's renderers and shows the custom item's model instead (once per pickup).</summary>
    public static void TryDecorate(Pickupable p)
    {
        if (p == null || Decorated.Contains(p.GetInstanceID()))
            return;
        var def = TaggedDef(p);
        if (def == null || def.BuildModel == null)
            return;
        Decorated.Add(p.GetInstanceID());
        BaseModelHider.HideBase(p);
        ItemArt.UseSourceFrom(p.gameObject);
        var model = def.BuildModel(p.transform);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = Quaternion.Euler(def.GroundModelRotation);
        ItemArt.SetSize(model.transform, def.GroundModelScale);
        var effect = p.GetComponent<HighlightEffect>();
        if (effect != null) effect.Refresh();
    }

    /// <summary>The custom item a world pickup is tagged as (null if none or not spawned).</summary>
    public static CustomItemDef TaggedDef(Pickupable p)
    {
        try
        {
            if (p == null || p.Object == null || !p.Object.IsValid) return null;
            return CustomItemRegistry.DefForProperty(p.customProperty);
        }
        catch
        {
            return null;
        }
    }

    public static void ScanPickups()
    {
        foreach (var p in Object.FindObjectsOfType<Pickupable>())
        {
            TryDecorate(p);
            BaseModelHider.Rehide(p); // the game re-enables throwable base meshes on impact
        }
    }

    // --- Pickup prompt: "Pick up: <custom name>" ------------------------------------------------------------

    private static FPP_Player _detectingPlayer;

    [HarmonyPrefix, HarmonyPatch(typeof(FPP_Player), nameof(FPP_Player.InteractSensorDetected))]
    private static void BeforeInteractSensorDetected(FPP_Player __instance) => _detectingPlayer = __instance;

    [HarmonyFinalizer, HarmonyPatch(typeof(FPP_Player), nameof(FPP_Player.InteractSensorDetected))]
    private static void AfterInteractSensorDetected() => _detectingPlayer = null;

    [HarmonyPrefix, HarmonyPriority(Priority.High), HarmonyPatch(typeof(InteractUI), nameof(InteractUI.SpawnPrompt))]
    private static void BeforeSpawnPrompt(ref string text) =>
        PatchGuard.Run("Custom items (prompt)", ref text, RenameInPrompt);

    private static void RenameInPrompt(ref string text)
    {
        var player = _detectingPlayer;
        if (player == null || player.currentDetected == null || string.IsNullOrEmpty(text)) return;
        var pickup = player.currentDetected.GetComponent<Pickupable>();
        if (pickup == null || pickup.assignedItem == null) return;
        var def = TaggedDef(pickup);
        if (def == null) return;
        var item = CustomItemRegistry.GetOrCreate(def, pickup.assignedItem);
        string baseName = pickup.assignedItem.GetItemName(colored: true);
        if (item != null && text.Contains(baseName))
            text = text.Replace(baseName, item.GetItemName(colored: true));
    }
}

/// <summary>DontDestroyOnLoad helper: periodic pickup scan / slot conversion, store-preview model templates.</summary>
public sealed class CustomItemHost : MonoBehaviour
{
    private static CustomItemHost _instance;
    private static GameObject _templatesRoot;
    private static readonly Dictionary<string, GameObject> Templates = new();
    private float _timer;

    internal static void Ensure()
    {
        if (_instance != null) return;
        var go = new GameObject("CaliMods_CustomItems") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<CustomItemHost>();
    }

    /// <summary>Hidden (inactive parent) model used as the store's 3D preview prefab (the preview instantiates it).</summary>
    internal static GameObject ModelTemplate(CustomItemDef def)
    {
        if (Templates.TryGetValue(def.Id, out var t) && t != null) return t;
        if (_templatesRoot == null)
        {
            _templatesRoot = new GameObject("CaliMods_CustomItemTemplates");
            _templatesRoot.SetActive(false);
            DontDestroyOnLoad(_templatesRoot);
        }
        t = def.BuildModel != null ? def.BuildModel(_templatesRoot.transform) : new GameObject(def.Id);
        Templates[def.Id] = t;
        return t;
    }

    private void Update()
    {
        _timer -= Time.unscaledDeltaTime;
        if (_timer > 0f) return;
        _timer = 2f;
        PatchGuard.Run("Custom items (scan)", () =>
        {
            CustomItemPatches.ScanPickups();
            var wm = WorldManager.Instance;
            if (wm != null && wm.localPlayer != null)
                CustomItemRegistry.ConvertSlots(wm.localPlayer.inventory);
        });
    }
}
