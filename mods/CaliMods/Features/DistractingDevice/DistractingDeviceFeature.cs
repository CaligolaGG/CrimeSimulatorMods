using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using CaliMods.Core;
using CaliMods.Core.CustomItems;
using I2.Loc;

namespace CaliMods.Features.DistractingDevice;

/// <summary>
/// "Distracting device": a Store item (custom-item framework) that needs the advanced electronics skill.
/// Left click places it on a floor or wall; the item in your slot becomes its remote. Left click with the remote:
/// the device beeps and nearby NPCs walk over to check it out (no alert, no police), smash it and go back to
/// their routine; a smashed device is lost. Picking the device up again gives it back (the remote goes).
/// See DistractingDeviceController (local use, hand models, remote upkeep), DistractorNet (beep/smash messages),
/// DistractorLure (NPC side + sound), DistractingDeviceSettings (tuning).
/// </summary>
internal static class DistractingDeviceFeature
{
    internal const string DisplayName = "Distracting device";

    internal static ModFeature Feature;
    internal static CustomItemDef Def;
    internal static ConfigEntry<int> Price;
    internal static ConfigEntry<int> StockPerSession;
    internal static ConfigEntry<float> HearingRange;
    internal static ConfigEntry<int> MaxNpcs;
    internal static ConfigEntry<float> BeepSeconds;
    internal static ConfigEntry<string> RequiredSkillId;
    internal static ConfigEntry<string> BaseItem;

    /// <summary>World copy that has been placed (stuck to a surface). Contains <see cref="CustomItemDef.Tag"/>.</summary>
    internal static string PlacedTag => Def.Tag + "_placed";
    /// <summary>Slot property prefix of the remote: Tag + "_remote:" + device NetworkId.Raw.</summary>
    internal static string RemotePrefix => Def.Tag + "_remote:";

    internal static void Register(ConfigFile config)
    {
        Feature = FeatureRegistry.Register(config, DisplayName,
            "Buy it in the computer Store (needs the advanced electronics skill). Left click to stick it on a floor or wall; " +
            "you keep its remote. Left click with the remote: it beeps and nearby people walk over to check it out " +
            "(they don't get suspicious or call the police), smash it and go back to what they were doing.",
            section: FeatureRegistry.ItemsSection);

        Price = config.Bind(Feature.Name, "Price", DistractingDeviceSettings.DefaultPrice,
            new ConfigDescription("Store price in credits.", new AcceptableValueRange<int>(1, 1000000)));
        StockPerSession = config.Bind(Feature.Name, "StockPerSession", DistractingDeviceSettings.DefaultStockPerSession,
            new ConfigDescription("Devices you can buy per game session (0 = unlimited).", new AcceptableValueRange<int>(0, 99)));
        HearingRange = config.Bind(Feature.Name, "HearingRange", DistractingDeviceSettings.DefaultHearingRange,
            new ConfigDescription("Radius (m) in which NPCs hear it.", new AcceptableValueRange<float>(3f, 50f)));
        MaxNpcs = config.Bind(Feature.Name, "MaxNpcs", DistractingDeviceSettings.DefaultMaxNpcs,
            new ConfigDescription("NPCs that come to look, nearest first (0 = everyone in range).", new AcceptableValueRange<int>(0, 20)));
        BeepSeconds = config.Bind(Feature.Name, "BeepSeconds", DistractingDeviceSettings.DefaultBeepSeconds,
            new ConfigDescription("Seconds it beeps per trigger.", new AcceptableValueRange<float>(1f, 20f)));
        RequiredSkillId = config.Bind(Feature.Name, "RequiredSkillId", "",
            "Advanced: exact id of the skill needed to buy/use it (empty = automatic: advanced electronics; every skill id is listed in the log).");
        BaseItem = config.Bind(Feature.Name, "BaseItem", "",
            "Advanced: name of the existing store item whose network prefab carries the device (empty = automatic; candidates in the log).");

        Feature.AddNumberField(Price, "Price (credits)", "Store price of a device.", 1, 1000000);
        Feature.AddNumberField(StockPerSession, "Devices per session", "How many you can buy per game session (empty or 0 = unlimited).", 0, 99);
        Feature.AddSlider(HearingRange, "Hearing range", "How far away people hear the beeping.", 3f, 50f, 1f, " m");
        Feature.AddNumberField(MaxNpcs, "People who come to look", "How many come over, nearest first (empty or 0 = everyone in range).", 0, 20);
        Feature.AddSlider(BeepSeconds, "Beep time", "How long it beeps each time you press the remote.", 1f, 20f, 0.5f, " s");

        Def = CustomItemRegistry.Register(new CustomItemDef
        {
            Id = "distractor",
            DisplayName = DisplayName,
            Enabled = () => Feature.IsOn(),
            Price = () => Price.Value,
            StockPerSession = () => StockPerSession.Value,
            BaseItemOverride = () => BaseItem.Value,
            RequiredSkillId = SkillId,
            Icon = () => DistractingDeviceVisuals.Icon,
            BuildModel = DistractingDeviceVisuals.BuildDevice,
            GroundModelScale = DistractingDeviceSettings.GroundModelScale,
            StorePreviewRotation = DistractingDeviceSettings.StorePreviewRotation,
            Reviews = new List<ItemReview>
            {
                new() { review = "Stuck it behind the shed. The whole family went out to look. Took the TV.", stars = 5 },
                new() { review = "The guy smashed it with his shoe. Worked though.", stars = 4 },
                new() { review = "Beeps exactly like my microwave. Now I don't trust my microwave.", stars = 3 },
            },
        });

        Price.SettingChanged += (_, _) => CustomItemRegistry.ApplyPrice(Def);
        Feature.Enabled.SettingChanged += (_, _) => CustomItemStore.RefreshButtons(Def);
        RequiredSkillId.SettingChanged += (_, _) => { _resolvedSkill = null; CustomItemStore.RefreshButtons(Def); };

        DistractingDeviceController.CreateHost();
    }

    // --- Required skill --------------------------------------------------------------------------------

    private static string _resolvedSkill;
    private static bool _loggedSkills;

    /// <summary>
    /// Id of the required skill: the config override, else the "advanced electronics" skill found in the local
    /// player's skill list (skill names are I2 terms, so both the term/id and the translation are searched).
    /// Empty while no player exists or when nothing matches (then nothing is required; logged).
    /// </summary>
    internal static string SkillId()
    {
        string manual = RequiredSkillId.Value?.Trim();
        if (!string.IsNullOrEmpty(manual)) return manual;
        if (_resolvedSkill != null) return _resolvedSkill;

        var skills = WorldManager.Instance?.localPlayer?.skillManager?.skills;
        if (skills == null || skills.Count == 0) return "";

        string Text(Skill s)
        {
            if (s == null) return "";
            string t = (s.skillID ?? "") + " " + (s.skillName ?? "");
            try { t += " " + LocalizationManager.GetTranslation(s.skillName); } catch { }
            return t.ToLowerInvariant();
        }

        if (!_loggedSkills)
        {
            _loggedSkills = true;
            Plugin.Log.LogInfo("Skills (id = name): " + string.Join(", ", skills.Where(s => s != null).Select(s =>
            {
                string tr = s.skillName;
                try { tr = LocalizationManager.GetTranslation(s.skillName) ?? s.skillName; } catch { }
                return $"{s.skillID} = {tr}";
            })));
        }

        string key = DistractingDeviceSettings.SkillKeyword.ToLowerInvariant();
        var electronic = skills.Where(s => Text(s).Contains(key)).ToList();
        // Advanced = says so, or needs another electronics skill first.
        var best = electronic.FirstOrDefault(s => Text(s).Contains("advanced") || Text(s).Contains("adv"))
                   ?? electronic.FirstOrDefault(s => s.otherSkillRequired != null && Text(s.otherSkillRequired).Contains(key))
                   ?? electronic.FirstOrDefault(s => s.otherSkillRequired != null);
        if (best == null)
        {
            Plugin.Log.LogWarning($"{DisplayName}: couldn't find the advanced electronics skill, no skill is required. Set RequiredSkillId in the config.");
            _resolvedSkill = "";
            return "";
        }
        _resolvedSkill = best.skillID;
        string name = best.skillName;
        try { name = LocalizationManager.GetTranslation(best.skillName) ?? name; } catch { }
        Plugin.Log.LogInfo($"{DisplayName}: requires skill '{name}' ({best.skillID}).");
        return _resolvedSkill;
    }

    /// <summary>True if the local player may use it (has the skill, or none is required).</summary>
    internal static bool HasSkill(FPP_Player player, out string skillName)
    {
        skillName = "";
        string id = SkillId();
        if (string.IsNullOrEmpty(id) || player == null || player.skillManager == null) return true;
        try
        {
            if (player.skillManager.CheckIfSkillLearned(id)) return true;
            skillName = LocalizationManager.GetTranslation(player.skillManager.ReturnSkillName(id));
        }
        catch { }
        if (string.IsNullOrEmpty(skillName)) skillName = id;
        return false;
    }
}
