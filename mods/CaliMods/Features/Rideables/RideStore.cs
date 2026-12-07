using System.Collections.Generic;
using System.Linq;
using CaliMods.Core;
using HarmonyLib;
using I2.Loc;
using UnityEngine;

namespace CaliMods.Features.Rideables;

/// <summary>
/// Sells the game's own bike and scooter (every ridable item in <c>Computer.Instance.itemScripts</c>) in the
/// computer Store, locked behind the first agility skill.
/// <para>Same technique as the custom-item store (Core/CustomItems/CustomItemStore): a clone of a regular
/// <c>ShopButton</c> made when the store page opens, not added to <c>ComputerStore.shopButtons</c> (stock saving
/// and restocking never touch it); its two networked properties (unspawned clone) are answered here: never
/// locked, unlimited stock. The skill lock is the store's own (<c>skillRequired</c>/<c>skillID</c>: price shows the
/// skill name, checkout refused). These are real items with their own network prefab, so the game's normal
/// <c>CompleteOrder</c> → drone delivery works unchanged. Price = the item's own value (what the store charges).</para>
/// </summary>
[HarmonyPatch]
internal static class RideStore
{
    private static readonly HashSet<ShopButton> Buttons = new();
    private static readonly Dictionary<Item, GameObject> PreviewModels = new();
    private static GameObject _previewRoot;
    private static string _skill;
    private static bool _loggedSkills;

    internal static bool Enabled => RideablesFeature.Feature.IsOn(RideablesFeature.SoldInStore);

    internal static void Refresh() => PatchGuard.Run("Ride store (refresh)", () =>
    {
        Buttons.RemoveWhere(b => b == null);
        foreach (var b in Buttons)
        {
            b.gameObject.SetActive(Enabled);
            ApplySkill(b);
            if (b.gameObject.activeSelf && b.store != null) b.CheckPrice();
        }
    });

    [HarmonyPrefix, HarmonyPatch(typeof(ComputerStore), "OnEnable")]
    private static void BeforeStoreEnable(ComputerStore __instance) => PatchGuard.Run("Ride store", () => EnsureButtons(__instance));

    private static void EnsureButtons(ComputerStore store)
    {
        Buttons.RemoveWhere(b => b == null);
        if (store.shopButtons == null || store.shopButtons.Count == 0 || Computer.Instance == null || Computer.Instance.itemScripts == null)
            return;
        var rideables = Computer.Instance.itemScripts
            .Where(i => i != null && RideablesFeature.KindOf(i) != RideKind.None && i.itemDropPrefab != null)
            .Distinct().ToList();
        foreach (var item in rideables)
        {
            var existing = Buttons.FirstOrDefault(b => b.store == store && b.assignedItem == item);
            if (existing != null)
            {
                existing.gameObject.SetActive(Enabled);
                ApplySkill(existing);
                continue;
            }
            if (!Enabled) continue;
            if (store.shopButtons.Any(b => b != null && b.assignedItem == item)) continue; // the game sells it already

            var template = store.shopButtons.First(b => b != null);
            var clone = Object.Instantiate(template.gameObject, template.transform.parent);
            clone.name = "CaliMods_Ride_" + item.name + "_Button";
            var button = clone.GetComponent<ShopButton>();
            Buttons.Add(button);

            button.store = store;
            button.assignedItem = item;
            button.displayPrefab = PreviewModel(item);
            button.displayOffset = Vector3.zero;
            button.displayRot = RideSettings.StorePreviewRotation;
            button.displayScale = template.displayScale;
            button.displayAmount = 1;
            button.requiredPrefToAppear = "";
            button.isBlocked = false;
            ApplySkill(button);
            button.reviews = RideablesFeature.KindOf(item) == RideKind.Scooter
                ? new List<ItemReview>
                {
                    new() { review = "Silent, fast, and nobody looks twice at a scooter.", stars = 5 },
                    new() { review = "Ran over my neighbour's gnome. And my neighbour.", stars = 4 },
                }
                : new List<ItemReview>
                {
                    new() { review = "Faster than running and no fuel. Great getaway vehicle.", stars = 5 },
                    new() { review = "Saddle could be softer.", stars = 4 },
                };
            button.medianRating = (float)button.reviews.Average(r => r.stars);

            clone.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
            clone.SetActive(true);
            button.SetDisabled(false);
            button.CheckPrice();
            Plugin.Log.LogInfo($"Ride store: '{item.itemName}' added to the store (price {item.value}, skill '{SkillId()}').");
        }
    }

    private static void ApplySkill(ShopButton button)
    {
        string id = SkillId();
        button.skillRequired = !string.IsNullOrEmpty(id);
        button.skillID = id ?? "";
    }

    /// <summary>
    /// The first agility skill: config override, else the agility skill that needs no other skill first
    /// (or whose name says 1 / I), from the local player's skill list. Empty if not found (logged).
    /// </summary>
    internal static string SkillId()
    {
        string manual = RideablesFeature.StoreSkillId.Value?.Trim();
        if (!string.IsNullOrEmpty(manual)) return manual;
        if (_skill != null) return _skill;
        var skills = WorldManager.Instance?.localPlayer?.skillManager?.skills;
        if (skills == null || skills.Count == 0) return "";

        string Text(Skill s)
        {
            string t = (s.skillID ?? "") + " " + (s.skillName ?? "");
            try { t += " " + LocalizationManager.GetTranslation(s.skillName); } catch { }
            return t.ToLowerInvariant();
        }
        if (!_loggedSkills)
        {
            _loggedSkills = true;
            Plugin.Log.LogInfo("Ride store: skills (id = name): " + string.Join(", ", skills.Where(s => s != null).Select(s =>
            {
                string tr = s.skillName;
                try { tr = LocalizationManager.GetTranslation(s.skillName) ?? s.skillName; } catch { }
                return $"{s.skillID} = {tr} (needs {(s.otherSkillRequired != null ? s.otherSkillRequired.skillID : "-")})";
            })));
        }
        string key = RideSettings.StoreSkillKeyword.ToLowerInvariant();
        var matches = skills.Where(s => s != null && Text(s).Contains(key)).ToList();
        var first = matches.FirstOrDefault(s => s.otherSkillRequired == null || !Text(s.otherSkillRequired).Contains(key))
                    ?? matches.FirstOrDefault(s => Text(s).Contains(" 1") || Text(s).EndsWith(" i"))
                    ?? matches.FirstOrDefault();
        if (first == null)
        {
            Plugin.Log.LogWarning("Ride store: couldn't find the agility skill, the bike and scooter need no skill. Set StoreSkillId in the config.");
            _skill = "";
            return "";
        }
        _skill = first.skillID;
        Plugin.Log.LogInfo($"Ride store: requires skill '{first.skillName}' ({first.skillID}).");
        return _skill;
    }

    /// <summary>Store preview: a plain copy of the drop prefab's meshes (the prefab itself is a network object).</summary>
    private static GameObject PreviewModel(Item item)
    {
        if (PreviewModels.TryGetValue(item, out var m) && m != null) return m;
        if (_previewRoot == null)
        {
            _previewRoot = new GameObject("CaliMods_RidePreviews");
            _previewRoot.SetActive(false);
            Object.DontDestroyOnLoad(_previewRoot);
        }
        var prefab = item.itemDropPrefab;
        var root = new GameObject("CaliMods_RidePreview_" + item.name);
        root.transform.SetParent(_previewRoot.transform, false);
        var toRoot = prefab.transform.worldToLocalMatrix;
        foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
        {
            Mesh mesh = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null) continue;
            string n = r.name.ToLowerInvariant();
            if (n.Contains("lod") && !n.Contains("lod0")) continue;
            var mtx = toRoot * r.transform.localToWorldMatrix;
            var go = new GameObject(r.name);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = mtx.GetColumn(3);
            go.transform.localRotation = mtx.rotation;
            go.transform.localScale = mtx.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
        }
        PreviewModels[item] = root;
        return root;
    }

    // --- Networked properties of the unspawned clone ---

    [HarmonyPrefix, HarmonyPatch(typeof(ShopButton), nameof(ShopButton.amountInStock), MethodType.Getter)]
    private static bool GetStock(ShopButton __instance, ref int __result)
    {
        if (!Buttons.Contains(__instance)) return true;
        __result = 99;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ShopButton), nameof(ShopButton.amountInStock), MethodType.Setter)]
    private static bool SetStock(ShopButton __instance) => !Buttons.Contains(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(ShopButton), nameof(ShopButton.isLocked), MethodType.Getter)]
    private static bool GetLocked(ShopButton __instance, ref bool __result)
    {
        if (!Buttons.Contains(__instance)) return true;
        __result = false;
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ShopButton), nameof(ShopButton.isLocked), MethodType.Setter)]
    private static bool SetLocked(ShopButton __instance) => !Buttons.Contains(__instance);
}
