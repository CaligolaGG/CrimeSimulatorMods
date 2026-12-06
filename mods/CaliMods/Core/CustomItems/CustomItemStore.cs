using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace CaliMods.Core.CustomItems;

/// <summary>
/// Store entries + delivery for every <see cref="CustomItemDef"/> (same technique as the grappling hook):
/// <para>Button: a clone of a regular <c>ShopButton</c> GameObject made when the store page opens. ShopButton is
/// a Fusion NetworkBehaviour; the clone is unspawned (Fusion's OnEnable/OnDisable only flip a flag), so its two
/// networked properties are answered here (never locked; stock = per-session limit minus this session's
/// purchases). Not added to <c>ComputerStore.shopButtons</c>, so stock saving/restocking never touch it.</para>
/// <para>Delivery (runs on the buyer, who owns drone and box): <c>CompleteOrder</c> skips custom items (drop
/// prefab nulled for that call); their counts ride on the <c>itemsToSpawn</c> array given to
/// <c>DroneDeliverySystem.SpawnDrone</c>, which becomes <c>DropBox.spawnOnBreak</c>; when the box breaks we spawn
/// each item's base prefab and tag it.</para>
/// </summary>
[HarmonyPatch]
public static class CustomItemStore
{
    private sealed class Pending { public readonly List<(CustomItemDef Def, GameObject Prefab, int Count)> Items = new(); }

    private static readonly Dictionary<ShopButton, CustomItemDef> Buttons = new();
    private static readonly ConditionalWeakTable<GameObject[], Pending> PendingByDelivery = new();
    private static readonly Dictionary<Item, GameObject> HiddenPrefabs = new();
    private static Pending _orderInProgress;

    private static bool IsOurs(ShopButton b, out CustomItemDef def)
    {
        def = null;
        return b != null && Buttons.TryGetValue(b, out def);
    }

    private static void CheckSession(CustomItemDef def)
    {
        object session = WorldManager.Instance != null ? WorldManager.Instance.Runner : null;
        if (session != null && !ReferenceEquals(session, def.Session))
        {
            def.Session = session;
            def.BoughtThisSession = 0;
        }
    }

    private static int RemainingStock(CustomItemDef def)
    {
        CheckSession(def);
        int limit = def.StockPerSession();
        return limit <= 0 ? 99 : Mathf.Max(0, limit - def.BoughtThisSession);
    }

    public static void RefreshButtons(CustomItemDef def) => PatchGuard.Run($"{def.DisplayName} (store buttons)", () =>
    {
        def.StoreButtons.RemoveWhere(b => b == null);
        foreach (var b in def.StoreButtons)
        {
            b.gameObject.SetActive(def.Enabled());
            ApplySkill(b, def);
            if (b.gameObject.activeSelf && b.store != null) b.CheckPrice();
        }
    });

    [HarmonyPrefix, HarmonyPatch(typeof(ComputerStore), "OnEnable")]
    private static void BeforeStoreEnable(ComputerStore __instance)
    {
        foreach (var def in CustomItemRegistry.All)
            PatchGuard.Run($"{def.DisplayName} (store)", () => EnsureButton(__instance, def));
    }

    private static void EnsureButton(ComputerStore store, CustomItemDef def)
    {
        def.StoreButtons.RemoveWhere(b => b == null);
        var existing = def.StoreButtons.FirstOrDefault(b => b.store == store);
        if (existing != null)
        {
            existing.gameObject.SetActive(def.Enabled());
            ApplySkill(existing, def);
            return;
        }
        if (!def.Enabled() || store.shopButtons == null || store.shopButtons.Count == 0)
            return;

        var baseItem = CustomItemRegistry.ChooseBase(def, store.shopButtons.Where(b => b != null).Select(b => b.assignedItem));
        if (baseItem == null)
        {
            Plugin.Log.LogWarning($"{def.DisplayName}: no suitable base item in the store, it can't be sold.");
            return;
        }
        var item = CustomItemRegistry.GetOrCreate(def, baseItem);
        var template = store.shopButtons.FirstOrDefault(b => b != null && b.assignedItem == baseItem)
                       ?? store.shopButtons.First(b => b != null);
        var clone = Object.Instantiate(template.gameObject, template.transform.parent);
        clone.name = "CaliMods_" + def.Id + "_Button";
        var button = clone.GetComponent<ShopButton>();
        Buttons[button] = def;
        def.StoreButtons.Add(button);

        button.store = store;
        button.assignedItem = item;
        button.displayPrefab = CustomItemHost.ModelTemplate(def);
        button.displayOffset = Vector3.zero;
        button.displayRot = def.StorePreviewRotation;
        button.displayScale = template.displayScale;
        button.displayAmount = 1;
        ApplySkill(button, def);
        button.requiredPrefToAppear = "";
        button.isBlocked = false;
        button.reviews = def.Reviews.Count > 0 ? def.Reviews : new List<ItemReview> { new() { review = "Does what it says.", stars = 4 } };
        button.medianRating = (float)button.reviews.Average(r => r.stars);

        clone.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
        clone.SetActive(true);
        button.SetDisabled(false);
        button.CheckPrice();
        Plugin.Log.LogInfo($"{def.DisplayName}: added to the store.");
    }

    /// <summary>Skill lock: the store shows the skill name instead of the price and won't sell it until learned.</summary>
    private static void ApplySkill(ShopButton button, CustomItemDef def)
    {
        string id = def.RequiredSkillId?.Invoke();
        button.skillRequired = !string.IsNullOrEmpty(id);
        button.skillID = id ?? "";
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ShopButton), nameof(ShopButton.amountInStock), MethodType.Getter)]
    private static bool GetStock(ShopButton __instance, ref int __result)
    {
        if (!IsOurs(__instance, out var def)) return true;
        __result = RemainingStock(def);
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ShopButton), nameof(ShopButton.amountInStock), MethodType.Setter)]
    private static bool SetStock(ShopButton __instance) => !IsOurs(__instance, out _);

    [HarmonyPrefix, HarmonyPatch(typeof(ShopButton), nameof(ShopButton.isLocked), MethodType.Getter)]
    private static bool GetLocked(ShopButton __instance, ref bool __result)
    {
        if (!IsOurs(__instance, out _)) return true;
        __result = false;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ShopButton), nameof(ShopButton.isLocked), MethodType.Setter)]
    private static bool SetLocked(ShopButton __instance) => !IsOurs(__instance, out _);

    [HarmonyPrefix, HarmonyPatch(typeof(ComputerStore), nameof(ComputerStore.CompleteOrder))]
    private static void BeforeCompleteOrder(ComputerStore __instance) => PatchGuard.Run("Custom items (order)", () =>
    {
        _orderInProgress = null;
        var pending = new Pending();
        foreach (var group in __instance.itemsInCart.Where(i => CustomItemRegistry.DefOf(i) != null).GroupBy(i => i))
        {
            var item = group.Key;
            pending.Items.Add((CustomItemRegistry.DefOf(item), item.itemDropPrefab, group.Count()));
            HiddenPrefabs[item] = item.itemDropPrefab;
            item.itemDropPrefab = null; // CompleteOrder skips items without a drop prefab
        }
        if (pending.Items.Count > 0)
            _orderInProgress = pending;
    });

    [HarmonyFinalizer, HarmonyPatch(typeof(ComputerStore), nameof(ComputerStore.CompleteOrder))]
    private static void AfterCompleteOrder()
    {
        foreach (var kv in HiddenPrefabs)
            if (kv.Key != null) kv.Key.itemDropPrefab = kv.Value;
        HiddenPrefabs.Clear();
        _orderInProgress = null;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(DroneDeliverySystem), nameof(DroneDeliverySystem.SpawnDrone))]
    private static void BeforeSpawnDrone(GameObject[] itemsToSpawn)
    {
        if (_orderInProgress == null || itemsToSpawn == null) return;
        PendingByDelivery.AddOrUpdate(itemsToSpawn, _orderInProgress);
        foreach (var (def, _, count) in _orderInProgress.Items)
        {
            CheckSession(def);
            def.BoughtThisSession += count; // counted only once the order really goes through
        }
        _orderInProgress = null;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(DropBox), nameof(DropBox.SpawnItems))]
    private static void BeforeDropBoxSpawn(DropBox __instance) => PatchGuard.Run("Custom items (delivery)", () =>
    {
        var key = __instance.spawnOnBreak;
        if (key == null || !PendingByDelivery.TryGetValue(key, out var pending) || __instance.spawned || !__instance.HasStateAuthority)
            return;
        PendingByDelivery.Remove(key); // once: SpawnItems may be started by several collisions
        foreach (var (def, prefab, count) in pending.Items)
        {
            if (prefab == null) continue;
            for (int i = 0; i < count; i++)
            {
                var pos = __instance.transform.position + new Vector3(Random.Range(-0.5f, 0.5f), 0.9f, Random.Range(-0.5f, 0.5f));
                var obj = __instance.Runner.Spawn(prefab, pos, Quaternion.identity);
                var pickup = obj != null ? obj.GetComponent<Pickupable>() : null;
                if (pickup == null) continue;
                pickup.RPC_SetCustomProperty(def.Tag);
                pickup.RPC_SpawnMarkerForAll();
                pickup.droppedByPlayer = true;
            }
            Plugin.Log.LogInfo($"{def.DisplayName}: delivered {count}.");
        }
    });
}
