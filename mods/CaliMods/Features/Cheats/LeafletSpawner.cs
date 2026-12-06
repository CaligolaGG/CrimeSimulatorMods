using System.Collections.Generic;
using System.Linq;
using CaliMods.Core;
using I2.Loc;
using UnityEngine;

namespace CaliMods.Features.Cheats;

/// <summary>
/// "Spawn leaflet" list of the Cheat menu: every skill leaflet in the game (<c>Item.isSkillBook</c>, from
/// <c>Computer.Instance.itemScripts</c>, the game's full item list, with a fallback to every loaded Item asset)
/// with a Spawn button. The leaflet is spawned like a dropped item (<c>Runner.Spawn(itemDropPrefab)</c> +
/// <c>PlayerInventory.SetDroppedValues</c>) in front of the local player, so it's networked and saved normally.
/// </summary>
internal static class LeafletSpawner
{
    private static List<CheatListEntry> _cache;
    private static float _cacheUntil;

    internal static void Register()
    {
        CheatRegistry.RegisterList(new CheatList
        {
            Name = "Spawn leaflet",
            Description = "Every skill leaflet in the game. Spawn drops one in front of you (\"learned\" = you already have that skill).",
            ButtonText = "Spawn",
            EmptyText = "Only available during a game.",
            Entries = Entries,
        });
    }

    private static IList<CheatListEntry> Entries()
    {
        if (_cache != null && Time.unscaledTime < _cacheUntil)
            return _cache;
        _cacheUntil = Time.unscaledTime + 2f;
        _cache = new List<CheatListEntry>();
        var player = WorldManager.Instance != null ? WorldManager.Instance.localPlayer : null;
        if (player == null)
            return _cache;

        IEnumerable<Item> items = Computer.Instance != null && Computer.Instance.itemScripts != null
            ? Computer.Instance.itemScripts
            : Resources.FindObjectsOfTypeAll<Item>();
        var leaflets = items
            .Where(i => i != null && i.isSkillBook && i.itemDropPrefab != null && !i.name.StartsWith("CaliMods"))
            .Distinct()
            .Select(i => (Item: i, Name: SafeName(i)))
            .OrderBy(x => x.Name, System.StringComparer.OrdinalIgnoreCase);

        foreach (var (item, name) in leaflets)
        {
            string label = name;
            string skill = SkillName(player, item.skillLearnID);
            if (!string.IsNullOrEmpty(skill) && !name.Contains(skill)) label += "  (" + skill + ")";
            if (Learned(player, item.skillLearnID)) label += "  - learned";
            var captured = item;
            _cache.Add(new CheatListEntry { Label = label, Run = () => Spawn(captured, name) });
        }
        return _cache;
    }

    private static string Spawn(Item item, string name)
    {
        var player = WorldManager.Instance != null ? WorldManager.Instance.localPlayer : null;
        if (player == null || player.Runner == null || !player.Runner.IsRunning)
            return "Only available during a game.";
        var cam = player.cameraTransform != null ? player.cameraTransform : player.transform;
        Vector3 forward = cam.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f) forward = player.transform.forward;
        Vector3 pos = player.transform.position + forward.normalized * 1.2f + Vector3.up * 1.2f;
        // Don't spawn inside a wall: stop in front of whatever is between the player and that point.
        Vector3 from = cam.position;
        if (Physics.Raycast(from, pos - from, out var hit, Vector3.Distance(from, pos), ~0, QueryTriggerInteraction.Ignore)
            && !hit.transform.IsChildOf(player.transform))
            pos = hit.point - (pos - from).normalized * 0.3f;

        var obj = player.Runner.Spawn(item.itemDropPrefab, pos, Quaternion.identity);
        var pickup = obj != null ? obj.GetComponent<Pickupable>() : null;
        if (pickup == null)
            return $"Couldn't spawn {name}.";
        player.inventory.SetDroppedValues(pickup, 0f, "");
        Plugin.Log.LogInfo($"Cheat menu: spawned leaflet '{item.itemName}' ({item.skillLearnID}).");
        _cacheUntil = 0f;
        return $"Spawned {name}.";
    }

    private static string SafeName(Item item)
    {
        try { return item.GetItemName(colored: false); }
        catch { return item.itemName; }
    }

    private static string SkillName(FPP_Player player, string skillId)
    {
        try
        {
            if (string.IsNullOrEmpty(skillId) || player.skillManager == null) return "";
            string term = player.skillManager.ReturnSkillName(skillId);
            if (string.IsNullOrEmpty(term)) return "";
            string translated = LocalizationManager.GetTranslation(term);
            return string.IsNullOrEmpty(translated) ? term : translated;
        }
        catch { return ""; }
    }

    private static bool Learned(FPP_Player player, string skillId)
    {
        try { return !string.IsNullOrEmpty(skillId) && player.skillManager != null && player.skillManager.CheckIfSkillLearned(skillId); }
        catch { return false; }
    }
}
