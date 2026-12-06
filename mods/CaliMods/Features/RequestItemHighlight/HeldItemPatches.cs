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
    // What the label currently shows, so OwnedCountRefresher can redraw it when the count changes.
    internal static Item ShownItem;
    internal static bool ShownHeldExtra;
    internal static int Shown;

    [HarmonyPostfix, HarmonyPatch(typeof(PlayerInventory), nameof(PlayerInventory.RefreshItemInfo))]
    private static void AfterRefreshItemInfo(PlayerInventory __instance) =>
        PatchGuard.Run("Owned count (held item)", () => AppendOwnedCount(__instance));

    private static void AppendOwnedCount(PlayerInventory __instance)
    {
        ShownItem = null;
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
        bool extra = !RequestTracker.IsIntact(heldDamage);
        if (extra)
            owned++; // the held copy always counts
        if (owned < 1)
            owned = 1;
        ShownItem = item;
        ShownHeldExtra = extra;
        Shown = owned;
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

/// <summary>
/// The held-item label is only rebuilt by the game when the inventory changes, so its count went stale: right
/// after a pickup the world copy is still in the scene for a moment (counted twice), and items dropped or
/// picked up elsewhere never updated it. Every 0.5 s this recomputes the count and, if it changed, asks the
/// game to rebuild the label (<c>RefreshItemInfo</c>: text only).
/// </summary>
internal sealed class OwnedCountRefresher : UnityEngine.MonoBehaviour
{
    private static OwnedCountRefresher _instance;
    private float _timer;

    internal static void CreateHost()
    {
        if (_instance != null) return;
        var go = new UnityEngine.GameObject("CaliMods_OwnedCountRefresher") { hideFlags = UnityEngine.HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<OwnedCountRefresher>();
    }

    private void Update()
    {
        _timer -= UnityEngine.Time.unscaledDeltaTime;
        if (_timer > 0f) return;
        _timer = 0.5f;
        PatchGuard.Run("Owned count (refresh)", () =>
        {
            var item = HeldItemPatches.ShownItem;
            var player = WorldManager.Instance != null ? WorldManager.Instance.localPlayer : null;
            if (item == null || player == null || player.inventory == null || player.drivingCar
                || !RequestItemHighlightFeature.Feature.IsOn(RequestItemHighlightFeature.OwnedCount))
                return;
            int n = RequestTracker.OwnedCount(item) + (HeldItemPatches.ShownHeldExtra ? 1 : 0);
            if (n < 1) n = 1;
            if (n != HeldItemPatches.Shown)
                player.inventory.RefreshItemInfo();
        });
    }
}
