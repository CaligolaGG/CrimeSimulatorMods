using System.Collections.Generic;
using BepInEx.Configuration;
using CaliMods.Core;
using CaliMods.Core.CustomItems;

namespace CaliMods.Features.Chloroform;

/// <summary>
/// "Chloroform": a Store item (custom-item framework, Core/CustomItems). Use it from behind an NPC: the NPC is
/// held for a few seconds (can't act, police call interrupted), then knocked out for a fraction of the stun
/// gun's duration. Limited uses (durability). See ChloroformController (use + first-person animation),
/// ChloroformHold (host-side hold), ChloroformNet (hold request to the host), ChloroformSettings (tuning).
/// </summary>
internal static class ChloroformFeature
{
    internal const string DisplayName = "Chloroform";

    internal static ModFeature Feature;
    internal static CustomItemDef Def;
    internal static ConfigEntry<int> Price;
    internal static ConfigEntry<int> StockPerSession;
    internal static ConfigEntry<int> Uses;
    internal static ConfigEntry<float> HoldSeconds;
    internal static ConfigEntry<float> KnockoutPercent;
    internal static ConfigEntry<string> BaseItem;

    internal static void Register(ConfigFile config)
    {
        Feature = FeatureRegistry.Register(config, DisplayName,
            "Buy it in the computer Store. Sneak behind someone and left click: they're held for a few seconds " +
            "(no police call), then knocked out. Each bottle has a limited number of uses.",
            section: FeatureRegistry.ItemsSection);

        Price = config.Bind(Feature.Name, "Price", ChloroformSettings.DefaultPrice,
            new ConfigDescription("Store price in credits.", new AcceptableValueRange<int>(1, 1000000)));
        StockPerSession = config.Bind(Feature.Name, "StockPerSession", ChloroformSettings.DefaultStockPerSession,
            new ConfigDescription("Bottles you can buy per game session (0 = unlimited).", new AcceptableValueRange<int>(0, 99)));
        Uses = config.Bind(Feature.Name, "Uses", ChloroformSettings.DefaultUses,
            new ConfigDescription("Uses per bottle before it's empty.", new AcceptableValueRange<int>(1, 50)));
        HoldSeconds = config.Bind(Feature.Name, "HoldSeconds", ChloroformSettings.DefaultHoldSeconds,
            new ConfigDescription("Seconds the NPC is held before passing out.", new AcceptableValueRange<float>(0.5f, 8f)));
        KnockoutPercent = config.Bind(Feature.Name, "KnockoutPercent", ChloroformSettings.DefaultKnockoutFraction * 100f,
            new ConfigDescription("Knock-out duration, % of the stun gun's.", new AcceptableValueRange<float>(10f, 200f)));
        BaseItem = config.Bind(Feature.Name, "BaseItem", "",
            "Advanced: name of the existing store item whose network prefab carries the chloroform (empty = automatic; candidates in the log).");

        Feature.AddNumberField(Price, "Price (credits)", "Store price of a bottle.", 1, 1000000);
        Feature.AddNumberField(StockPerSession, "Bottles per session", "How many you can buy per game session (empty or 0 = unlimited).", 0, 99);
        Feature.AddNumberField(Uses, "Uses per bottle", "Uses before the bottle is empty (it breaks like a worn-out tool).", 1, 50);
        Feature.AddSlider(HoldSeconds, "Hold time", "How long the NPC is held (can't act, no police call) before passing out.", 0.5f, 8f, 0.5f, " s");
        Feature.AddSlider(KnockoutPercent, "Knock-out time", "Knock-out duration compared to the stun gun (100% = same).", 10f, 200f, 5f, "%");

        Def = CustomItemRegistry.Register(new CustomItemDef
        {
            Id = "chloroform",
            DisplayName = DisplayName,
            Enabled = () => Feature.IsOn(),
            Price = () => Price.Value,
            StockPerSession = () => StockPerSession.Value,
            BaseItemOverride = () => BaseItem.Value,
            Icon = () => ChloroformVisuals.Icon,
            BuildModel = ChloroformVisuals.BuildModel,
            GroundModelRotation = new UnityEngine.Vector3(90f, 0f, 0f),
            GroundModelScale = ChloroformSettings.GroundModelScale,
            StorePreviewRotation = ChloroformSettings.StorePreviewRotation,
            Reviews = new List<ItemReview>
            {
                new() { review = "My neighbour finally stopped calling the police on me. For about a minute.", stars = 5 },
                new() { review = "Smells sweet. Woke up on the kitchen floor. 4 stars.", stars = 4 },
                new() { review = "You have to sneak up on them. Nobody tells you that.", stars = 3 },
            },
        });

        Price.SettingChanged += (_, _) => CustomItemRegistry.ApplyPrice(Def);
        Feature.Enabled.SettingChanged += (_, _) => CustomItemStore.RefreshButtons(Def);

        ChloroformController.CreateHost();
    }
}
