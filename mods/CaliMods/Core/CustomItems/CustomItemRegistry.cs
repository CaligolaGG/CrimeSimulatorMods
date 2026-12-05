using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CaliMods.Core.CustomItems;

/// <summary>
/// Mod items sold in the computer Store, without new network prefabs (Fusion only spawns registered ones):
/// physically a custom item is an existing store item's drop prefab (the "base item") whose
/// <c>Pickupable.customProperty</c> / <c>ItemSlot.customPropertyPerItem</c> contains the item's tag. The game
/// keeps that property through drop, pickup, save and load. On mod clients a slot holding a tagged copy gets a
/// runtime clone of the base <c>Item</c> (own name/icon/price, special flags cleared, <c>itemDropPrefab</c> =
/// base prefab so drop/death/save keep working) and tagged pickups show the item's own model.
/// Store + delivery: <see cref="CustomItemStore"/>; inventory/world: <see cref="CustomItemPatches"/>.
/// (The grappling hook predates this and has its own copy of the same mechanism in Features/GrapplingHook.)
/// </summary>
public static class CustomItemRegistry
{
    public static readonly List<CustomItemDef> All = new();
    private static readonly HashSet<string> LoggedCandidates = new();

    public static CustomItemDef Register(CustomItemDef def)
    {
        All.Add(def);
        CustomItemHost.Ensure();
        return def;
    }

    /// <summary>The definition a runtime item clone belongs to, or null.</summary>
    public static CustomItemDef DefOf(Item item)
    {
        if (item == null) return null;
        foreach (var def in All)
            if (def.Items.Contains(item)) return def;
        return null;
    }

    public static bool Is(Item item, CustomItemDef def) => item != null && def != null && def.Items.Contains(item);

    /// <summary>The definition whose tag is in <paramref name="property"/>, or null.</summary>
    public static CustomItemDef DefForProperty(string property)
    {
        if (string.IsNullOrEmpty(property)) return null;
        foreach (var def in All)
            if (property.Contains(def.Tag)) return def;
        return null;
    }

    /// <summary>The item clone of <paramref name="def"/> for this base item (cached; created on first use).</summary>
    public static Item GetOrCreate(CustomItemDef def, Item baseItem)
    {
        if (def == null || baseItem == null) return null;
        if (def.Items.Contains(baseItem)) return baseItem;
        if (def.ItemByBase.TryGetValue(baseItem, out var existing) && existing != null) return existing;

        ItemArt.UseSourceFrom(baseItem.itemDropPrefab);
        var item = Object.Instantiate(baseItem);
        item.name = "CaliMods_" + def.Id;
        item.hideFlags = HideFlags.DontUnloadUnusedAsset;
        item.itemName = def.NameKey;
        item.itemNameExtra = "";
        item.itemSlotIcon = def.Icon?.Invoke();
        item.iconSizeMulti = 1f;
        item.flipIconX = false;
        item.iconColor = new Color32(255, 255, 255, 255);
        item.itemNameColor = def.NameColor;
        item.canStack = false;
        item.isMoney = item.isLoot = item.isWeapon = item.isSkillBook = item.isAmmo = false;
        item.isCreditCard = item.isAccessCard = item.isGoldenCard = item.isItemUpgrade = false;
        item.isElectronicallyLocked = item.isVIPItem = item.isRequested = false;
        item.isArmorVest = item.isFirstAid = false;
        item.hasToBeCarried = item.requireSkillToCarry = false;
        item.unavailableInDemo = false;
        item.achievementOnPurchase = "";
        item.showUsePrompt = false;
        item.value = def.Price();

        def.ItemByBase[baseItem] = item;
        def.Items.Add(item);
        Plugin.Log.LogInfo($"{def.DisplayName}: using '{baseItem.itemName}' as base item (network prefab '{baseItem.itemDropPrefab?.name}').");
        return item;
    }

    public static void ApplyPrice(CustomItemDef def)
    {
        foreach (var item in def.Items)
            item.value = def.Price();
        CustomItemStore.RefreshButtons(def);
    }

    /// <summary>Hard requirements for a base item: pickup prefab, not stackable/loot/carried/money/ammo.</summary>
    public static bool IsCandidateBase(Item i) =>
        i != null && DefOf(i) == null && !i.canStack && !i.isLoot && !i.hasToBeCarried && !i.isMoney && !i.isAmmo
        && i.itemDropPrefab != null && i.itemDropPrefab.GetComponent<Pickupable>() != null
        && !i.itemDropPrefab.name.StartsWith("CaliMods");

    private static bool IsSaveable(Item i) =>
        i.itemDropPrefab.GetComponents<Component>().Any(c => c != null && c.GetType().Name == "ES3Prefab");

    private static int Score(Item i) =>
        (IsSaveable(i) ? 8 : 0) + (!i.isWeapon ? 4 : 0)
        + (!i.isSkillBook && !i.isCreditCard && !i.isAccessCard && !i.isGoldenCard && !i.isItemUpgrade
           && !i.isElectronicallyLocked && !i.isArmorVest && !i.isFirstAid ? 2 : 0);

    /// <summary>Best base among the store's items (override first, then score, ties by name: deterministic).</summary>
    public static Item ChooseBase(CustomItemDef def, IEnumerable<Item> storeItems)
    {
        var candidates = storeItems.Where(IsCandidateBase).Distinct()
            .OrderByDescending(Score).ThenBy(i => i.itemName, StringComparer.Ordinal).ToList();
        if (LoggedCandidates.Add(def.Id))
            Plugin.Log.LogInfo($"{def.DisplayName} base item candidates (best first): " +
                               (candidates.Count == 0 ? "none" : string.Join(", ", candidates.Select(c => $"{c.itemName} [{Score(c)}]"))));
        string wanted = def.BaseItemOverride?.Invoke()?.Trim();
        if (!string.IsNullOrEmpty(wanted))
        {
            var match = candidates.FirstOrDefault(c => string.Equals(c.itemName, wanted, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match;
            Plugin.Log.LogWarning($"{def.DisplayName}: base item '{wanted}' isn't a valid candidate, using the automatic choice.");
        }
        return candidates.FirstOrDefault();
    }

    /// <summary>Turns a slot holding a tagged copy into its custom item (icon included).</summary>
    public static void ConvertSlot(ItemSlot slot)
    {
        if (slot == null || slot.assignedItem == null || DefOf(slot.assignedItem) != null || slot.customPropertyPerItem == null)
            return;
        CustomItemDef def = null;
        foreach (var prop in slot.customPropertyPerItem)
            if ((def = DefForProperty(prop)) != null) break;
        if (def == null) return;
        var item = GetOrCreate(def, slot.assignedItem);
        if (item == null) return;
        slot.assignedItem = item;
        foreach (var img in new[] { slot.itemImage, slot.itemDamageImage })
        {
            if (img == null) continue;
            img.sprite = item.itemSlotIcon;
            img.transform.localScale = Vector3.one;
        }
        if (slot.itemImage != null) slot.itemImage.color = Color.white;
    }

    public static void ConvertSlots(PlayerInventory inventory)
    {
        if (inventory == null || inventory.itemSlots == null) return;
        foreach (var slot in inventory.itemSlots)
            ConvertSlot(slot);
    }

    /// <summary>The custom item in the current slot (not while carrying something big / placing furniture), or null.</summary>
    public static CustomItemDef HeldDef(PlayerInventory inv)
    {
        if (inv == null || inv.itemSlots == null || inv.currentItemIndex < 0 || inv.currentItemIndex >= inv.itemSlots.Count)
            return null;
        if (inv.weaponManager == null || inv.weaponManager.isCarrying || inv.weaponManager.furnitureMode)
            return null;
        var slot = inv.itemSlots[inv.currentItemIndex];
        return slot != null ? DefOf(slot.assignedItem) : null;
    }

    public static bool IsHolding(PlayerInventory inv, CustomItemDef def) => def != null && HeldDef(inv) == def;
}
