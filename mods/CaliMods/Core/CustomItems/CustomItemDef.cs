using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaliMods.Core.CustomItems;

/// <summary>
/// Describes a mod item sold in the computer Store. See <see cref="CustomItemRegistry"/> for how such an item
/// exists in the game (an existing item's network prefab tagged through <c>customProperty</c>).
/// </summary>
public sealed class CustomItemDef
{
    /// <summary>Short unique id, e.g. "chloroform". Tag = "calimods_item_" + Id, name key = "calimods_item_name_" + Id.</summary>
    public string Id;
    public string DisplayName;
    public Color32 NameColor = new(255, 214, 140, 255);

    public Func<bool> Enabled = () => true;
    public Func<int> Price = () => 100;
    /// <summary>Copies per game session the local player can buy (0 = unlimited).</summary>
    public Func<int> StockPerSession = () => 0;
    /// <summary>Optional base item name override (empty = automatic choice).</summary>
    public Func<string> BaseItemOverride = () => "";
    /// <summary>Optional skill id the store requires to buy it (game's <c>ShopButton.skillRequired</c>; empty = none).</summary>
    public Func<string> RequiredSkillId = () => "";

    public Func<Sprite> Icon;
    /// <summary>Builds the item's 3D model (natural size, colliders removed) under the given parent (may be null).</summary>
    public Func<Transform, GameObject> BuildModel;
    /// <summary>Rotation of the model when the item lies on the ground (relative to the pickup).</summary>
    public Vector3 GroundModelRotation = Vector3.zero;
    public float GroundModelScale = 1f;
    public Vector3 StorePreviewRotation = new(-20f, 30f, 0f);
    public List<ItemReview> Reviews = new();

    /// <summary>True: holding it shows empty hands and the hand's attack ("Use") is disabled.</summary>
    public bool EmptyHandsAndNoAttack = true;

    /// <summary>
    /// Optional fixed tag, for items that existed before this framework (the grappling hook's copies in saves and
    /// in the world carry "calimods_grapple"). No tag may contain another item's tag.
    /// </summary>
    public string TagOverride;

    public string Tag => string.IsNullOrEmpty(TagOverride) ? "calimods_item_" + Id : TagOverride;
    public string NameKey => "calimods_item_name_" + Id;

    // --- Runtime state (managed by CustomItemRegistry / CustomItemStore) ---
    internal readonly Dictionary<Item, Item> ItemByBase = new();
    internal readonly HashSet<Item> Items = new();
    internal int BoughtThisSession;
    internal object Session;
    internal readonly HashSet<ShopButton> StoreButtons = new();
}
