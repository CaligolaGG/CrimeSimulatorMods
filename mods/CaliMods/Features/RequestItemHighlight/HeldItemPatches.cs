using CaliMods.Core;
using HarmonyLib;

namespace CaliMods.Features.RequestItemHighlight;

/// <summary>
/// The bar above the hotbar ("'Astar' budget smartphone 🔗 | [F] Drop / place") is built by
/// <c>PlayerInventory.RefreshItemInfo()</c> (called on slot switch, pickup, drop, carry...): name +
/// tags/sprites, then " | " + key hints. We insert " (owned:N)" right after the item name.
/// N counts the held copy too (minimum 1), like the pickup prompt.
/// </summary>
[HarmonyPatch]
internal static class HeldItemPatches
{
    [HarmonyPostfix, HarmonyPatch(typeof(PlayerInventory), nameof(PlayerInventory.RefreshItemInfo))]
    private static void AfterRefreshItemInfo(PlayerInventory __instance) =>
        PatchGuard.Run("Owned count (held item)", () => AppendOwnedCount(__instance));

    private static void AppendOwnedCount(PlayerInventory __instance)
    {
        if (!RequestItemHighlightFeature.Feature.IsOn(RequestItemHighlightFeature.OwnedCount))
            return;

        var player = __instance.player;
        var wm = WorldManager.Instance;
        if (player == null || wm == null || player != wm.localPlayer || player.drivingCar)
            return;
        var weapons = __instance.weaponManager;
        if (weapons == null || weapons.furnitureMode)
            return;

        Item item;
        float heldDamage;
        if (weapons.isCarrying && weapons.carriedItem != null)
        {
            item = weapons.carriedItem;
            heldDamage = weapons.carriedItemDamage;
        }
        else
        {
            if (__instance.itemSlots == null || __instance.currentItemIndex < 0 || __instance.currentItemIndex >= __instance.itemSlots.Count)
                return;
            var slot = __instance.itemSlots[__instance.currentItemIndex];
            if (slot == null || slot.assignedItem == null)
                return;
            item = slot.assignedItem;
            heldDamage = slot.damagesPerItem != null && slot.damagesPerItem.Count >= slot.amount && slot.amount > 0
                ? slot.ReturnCurrentDamage()
                : 0f;
        }
        if (item.isMoney)
            return;

        var label = __instance.currentItemInfoTxt;
        if (label == null || string.IsNullOrEmpty(label.text))
            return;

        RequestTracker.Invalidate(); // the inventory just changed
        int owned = RequestTracker.OwnedCount(item);
        if (!RequestTracker.IsIntact(heldDamage))
            owned++; // the held copy always counts
        if (owned < 1)
            owned = 1;
        string suffix = $" (owned:{owned})";

        // Right after the name when the label starts with it, else before the first key hint.
        string text = label.text;
        string name = item.GetItemName(colored: true);
        int at = text.StartsWith(name) ? name.Length : text.IndexOf(" | ", System.StringComparison.Ordinal);
        label.text = at >= 0 ? text.Insert(at, suffix) : text + suffix;
        if (__instance.refreshLayoutInfo != null)
            __instance.refreshLayoutInfo.Refresh();
    }
}
