using System.Collections.Generic;
using UnityEngine;

namespace CaliMods.Features.RequestItemHighlight;

internal enum RequestStatus
{
    /// <summary>Not in any item request (or the requests aren't available).</summary>
    None,
    /// <summary>An open item request still needs it: you don't own enough copies yet.</summary>
    Needed,
    /// <summary>In an item request that is claimed, or you already own enough copies for the open ones.</summary>
    Fulfilled,
}

/// <summary>
/// Reads the item requests from the computer (<c>Computer.Instance.requests.allRequests</c>) and counts
/// owned items the same way the game's request page does (<c>ItemRequestUI.Refresh</c>): local inventory
/// + items inside the truck (<c>WorldManager.truckItemsSaver.sensor</c>), plus every item lying around
/// when in the hideout. Copies count only if their damage (rounded to a whole %) is at most <c>MaxDamage</c> % (default 100 = all; 0 = undamaged only). Results are cached for a short time; only queried while looking at an item.
/// </summary>
internal static class RequestTracker
{
    private const float CacheSeconds = 0.5f;

    private static float _lastRefresh = -999f;
    private static bool _requestsAvailable;
    private static readonly Dictionary<Item, int> RequiredByOpenRequests = new();
    private static readonly HashSet<Item> InCompletedRequests = new();
    private static readonly Dictionary<Item, int> Owned = new();
    private static readonly HashSet<Pickupable> Seen = new();
    private static readonly HashSet<Pickupable> Counted = new();
    /// <summary>Damage % of copies left out by the damage limit, per item (for the diagnostic log).</summary>
    private static readonly Dictionary<Item, List<float>> Excluded = new();

    internal static RequestStatus GetStatus(Item item)
    {
        if (item == null)
            return RequestStatus.None;
        RefreshIfStale();

        if (RequiredByOpenRequests.TryGetValue(item, out int required))
            return OwnedCount(item) >= required ? RequestStatus.Fulfilled : RequestStatus.Needed;
        if (InCompletedRequests.Contains(item))
            return RequestStatus.Fulfilled;
        if (!_requestsAvailable && item.isRequested) // fallback: the game's own flag (open requests only)
            return OwnedCount(item) > 0 ? RequestStatus.Fulfilled : RequestStatus.Needed;
        return RequestStatus.None;
    }

    internal static int OwnedCount(Item item)
    {
        if (item == null)
            return 0;
        RefreshIfStale();
        return Owned.TryGetValue(item, out int n) ? n : 0;
    }

    /// <summary>
    /// Owned count shown in the pickup prompt: like <see cref="OwnedCount(Item)"/>, plus the looked-at copy
    /// itself when it wasn't already counted (lying outside the truck/hideout, or over the damage limit),
    /// so the minimum is 1.
    /// </summary>
    internal static int OwnedCountIncluding(Pickupable lookedAt)
    {
        if (lookedAt == null || lookedAt.assignedItem == null)
            return 0;
        int n = OwnedCount(ItemOf(lookedAt));
        return Counted.Contains(lookedAt) ? n : n + 1;
    }

    /// <summary>
    /// The item a world copy really is: mod items (grappling hook, chloroform, distracting device...) lie in the
    /// world as a tagged copy of another item (e.g. the Axe), so <c>assignedItem</c> is that base item; count them
    /// under their own item, like the converted inventory copies.
    /// </summary>
    internal static Item ItemOf(Pickupable p)
    {
        if (p == null) return null;
        var def = CaliMods.Core.CustomItems.CustomItemPatches.TaggedDef(p);
        return def != null ? CaliMods.Core.CustomItems.CustomItemRegistry.GetOrCreate(def, p.assignedItem) ?? p.assignedItem : p.assignedItem;
    }

    /// <summary>Same for a slot whose tagged copy hasn't been converted yet (conversion runs every 2 s).</summary>
    private static Item ItemOf(ItemSlot slot)
    {
        var item = slot.assignedItem;
        if (item == null || CaliMods.Core.CustomItems.CustomItemRegistry.DefOf(item) != null || slot.customPropertyPerItem == null) return item;
        foreach (var prop in slot.customPropertyPerItem)
        {
            var def = CaliMods.Core.CustomItems.CustomItemRegistry.DefForProperty(prop);
            if (def != null) return CaliMods.Core.CustomItems.CustomItemRegistry.GetOrCreate(def, item) ?? item;
        }
        return item;
    }

    /// <summary>Damage % of the copies of <paramref name="item"/> the damage limit left out (empty if none).</summary>
    internal static IReadOnlyList<float> ExcludedDamages(Item item)
    {
        RefreshIfStale();
        return item != null && Excluded.TryGetValue(item, out var list) ? list : System.Array.Empty<float>();
    }

    /// <summary>Forces a refresh on the next query (e.g. right after a pickup changed the inventory).</summary>
    internal static void Invalidate() => _lastRefresh = -999f;

    private static void RefreshIfStale()
    {
        if (Time.unscaledTime - _lastRefresh < CacheSeconds)
            return;
        _lastRefresh = Time.unscaledTime;
        RefreshRequests();
        RefreshOwned();
    }

    private static void RefreshRequests()
    {
        RequiredByOpenRequests.Clear();
        InCompletedRequests.Clear();
        _requestsAvailable = false;

        var computer = Computer.Instance;
        var page = computer != null ? computer.requests : null;
        if (page == null || page.allRequests == null)
            return;
        _requestsAvailable = true;

        foreach (var request in page.allRequests)
        {
            if (request == null || request.requests == null)
                continue;
            if (!TryReadState(request, out bool completed, out bool dlcNotOwned) || dlcNotOwned)
                continue;

            foreach (var entry in request.requests)
            {
                var item = entry?.requestedItem;
                if (item == null)
                    continue;
                if (completed)
                    InCompletedRequests.Add(item);
                else
                    RequiredByOpenRequests[item] = RequiredByOpenRequests.TryGetValue(item, out int n) ? n + 1 : 1;
            }
        }
    }

    /// <summary><c>isCompleted</c>/<c>dlcNotOwned</c> are Fusion [Networked] properties: readable only once spawned.</summary>
    private static bool TryReadState(ItemRequestUI request, out bool completed, out bool dlcNotOwned)
    {
        completed = dlcNotOwned = false;
        try
        {
            if (request.Object == null || !request.Object.IsValid)
                return false;
            completed = request.isCompleted;
            dlcNotOwned = request.requiredDLC && request.dlcNotOwned;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void RefreshOwned()
    {
        Owned.Clear();
        Seen.Clear();
        Counted.Clear();
        Excluded.Clear();

        var wm = WorldManager.Instance;
        if (wm == null)
            return;

        var player = wm.localPlayer;
        if (player != null && player.inventory != null && player.inventory.itemSlots != null)
        {
            bool carriedIsInSlot = false;
            var weapons = player.inventory.weaponManager;
            var carried = weapons != null && weapons.isCarrying ? weapons.carriedItem : null;
            foreach (var slot in player.inventory.itemSlots)
            {
                if (slot == null || slot.assignedItem == null)
                    continue;
                var slotItem = ItemOf(slot);
                if (slot.assignedItem == carried)
                    carriedIsInSlot = true;

                // One damage value per stacked copy; items without damage tracking count as intact.
                var damages = slot.damagesPerItem;
                if (damages == null || damages.Count == 0)
                {
                    Add(slotItem, Mathf.Max(1, slot.amount));
                    continue;
                }
                int intact = 0;
                foreach (float d in damages)
                {
                    if (IsIntact(d))
                        intact++;
                    else
                        Exclude(slotItem, d);
                }
                if (intact > 0)
                    Add(slotItem, intact);
            }
            // Big items (hasToBeCarried) are held in the hands, not in a slot.
            if (carried != null && !carriedIsInSlot)
            {
                if (IsIntact(weapons.carriedItemDamage))
                    Add(carried, 1);
                else
                    Exclude(carried, weapons.carriedItemDamage);
            }
        }

        var truck = wm.truckItemsSaver;
        if (truck != null && truck.sensor != null)
        {
            foreach (var go in truck.sensor.Detections)
                AddPickupable(go);
        }

        // In the hideout everything lying around is yours. (Not on job maps, where the scene is full of loot.)
        if (wm.loadedMapName == "PlayerHideout")
        {
            foreach (var go in GameObject.FindGameObjectsWithTag("Pickupable"))
                AddPickupable(go);
        }
    }

    private static void AddPickupable(GameObject go)
    {
        if (go == null)
            return;
        var p = go.GetComponent<Pickupable>();
        if (p == null || p.assignedItem == null || p.assignedItem.isMoney || !Seen.Add(p))
            return;
        // Not spawned (yet / anymore, e.g. mid-pickup on a client): skip it, it can't be read.
        if (!TryGetDamage(p, out float damage))
            return;
        if (IsIntact(damage))
        {
            Counted.Add(p);
            Add(ItemOf(p), 1);
        }
        else
        {
            Exclude(ItemOf(p), damage);
        }
    }

    /// <summary>
    /// <c>Pickupable.currentDamage</c> is a Fusion [Networked] property: it throws unless the object is spawned.
    /// On clients, items being picked up / moved / despawned can be in the scene (and in sensors) without
    /// being spawned, so always read it through here.
    /// </summary>
    internal static bool TryGetDamage(Pickupable p, out float damage)
    {
        damage = 0f;
        try
        {
            if (p == null || p.Object == null || !p.Object.IsValid)
                return false;
            damage = p.currentDamage;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void Exclude(Item item, float damage)
    {
        if (!Excluded.TryGetValue(item, out var list))
            Excluded[item] = list = new List<float>();
        list.Add(damage);
    }

    /// <summary>
    /// A copy counts as owned when its damage, rounded to a whole %, is at most the MaxDamage setting
    /// (0 = undamaged only, 100 = all). Rounding matches the slider's whole-% steps and ignores tiny scuffs
    /// (each impact adds a fraction of a % to loot, invisible in the game's UI).
    /// </summary>
    internal static bool IsIntact(float damage) => Mathf.Round(damage) <= RequestItemHighlightFeature.MaxDamage.Value + 0.001f;

    private static void Add(Item item, int n) => Owned[item] = Owned.TryGetValue(item, out int c) ? c + n : n;
}
