using System.Collections.Generic;
using BepInEx.Configuration;
using CaliMods.Core;
using CaliMods.Core.CustomItems;
using UnityEngine;

namespace CaliMods.Features.GrapplingHook;

/// <summary>
/// "Grappling hook": a buyable item (computer Store, drone delivery). Hold it and left click to shoot the
/// hook at a surface; then hold left click to climb up the rope, right click to go down, middle click (or
/// jump) to let go. WASD swings you around while hanging; you can switch to other items (e.g. the glass
/// knife) and keep hanging. Store, delivery, inventory and world handling come from the custom-item framework
/// (Core/CustomItems, <see cref="Def"/>); GrappleController (hanging), GrappleNet (rope shown to other players),
/// HookVisuals (model/rope/icon), GrapplingHookSettings (tuning).
/// Every player who uses or sees the hook needs the mod.
/// </summary>
internal static class GrapplingHookFeature
{
    internal const string DisplayName = "Grappling hook";

    internal static ModFeature Feature;
    internal static CustomItemDef Def;
    internal static ConfigEntry<int> Price;
    internal static ConfigEntry<int> StockPerSession;
    internal static ConfigEntry<int> Uses;
    internal static ConfigEntry<float> Range;
    internal static ConfigEntry<float> ClimbSpeed;
    internal static ConfigEntry<float> SwingSpeed;
    internal static ConfigEntry<string> BaseItem;

    internal static void Register(ConfigFile config)
    {
        Feature = FeatureRegistry.Register(config, DisplayName,
            "Buy it in the computer Store. Left click: shoot the hook / climb up. Right click: climb down. " +
            "Middle click or jump: let go. WASD: swing. You can switch to other items while hanging.",
            section: FeatureRegistry.ItemsSection);

        Price = config.Bind(Feature.Name, "Price", GrapplingHookSettings.DefaultPrice,
            new ConfigDescription("Store price in credits.", new AcceptableValueRange<int>(1, 1000000)));
        Range = config.Bind(Feature.Name, "Range", GrapplingHookSettings.DefaultRange,
            new ConfigDescription("How far the hook can be shot (m).", new AcceptableValueRange<float>(5f, 60f)));
        ClimbSpeed = config.Bind(Feature.Name, "ClimbSpeed", GrapplingHookSettings.DefaultClimbSpeed,
            new ConfigDescription("Climbing speed up/down the rope (m/s).", new AcceptableValueRange<float>(0.5f, 8f)));
        SwingSpeed = config.Bind(Feature.Name, "SwingSpeed", GrapplingHookSettings.DefaultSwingSpeed,
            new ConfigDescription("How fast WASD moves you around while hanging (m/s).", new AcceptableValueRange<float>(0f, 5f)));
        StockPerSession = config.Bind(Feature.Name, "StockPerSession", GrapplingHookSettings.DefaultStockPerSession,
            new ConfigDescription("How many hooks you can buy per game session (0 = unlimited).", new AcceptableValueRange<int>(0, 99)));
        Uses = config.Bind(Feature.Name, "Uses", GrapplingHookSettings.DefaultUses,
            new ConfigDescription("Durability: how many times a hook can be used before it breaks (0 = never breaks).",
                new AcceptableValueRange<int>(0, 999)));
        BaseItem = config.Bind(Feature.Name, "BaseItem", "",
            "Advanced: name of the existing store item whose network prefab carries the hook (empty = automatic; " +
            "the candidates are listed in the log). Change only if the automatic choice misbehaves.");

        Feature.AddNumberField(Price, "Price (credits)", "Store price of the grappling hook.", 1, 1000000);
        Feature.AddNumberField(StockPerSession, "Hooks per session",
            "How many hooks you can buy in the Store per game session (empty or 0 = unlimited).", 0, 99);
        Feature.AddNumberField(Uses, "Uses per hook",
            "Durability: how many times a hook holds before it breaks (empty or 0 = never breaks). Skills that reduce tool wear apply; the repair bench repairs it.", 0, 999);
        Feature.AddSlider(Range, "Range", "How far the hook can be shot.", 5f, 60f, 1f, " m");
        Feature.AddSlider(ClimbSpeed, "Climb speed", "Speed when climbing up or down the rope.", 0.5f, 8f, 0.1f, " m/s");
        Feature.AddSlider(SwingSpeed, "Swing speed", "How fast WASD moves you around while hanging.", 0f, 5f, 0.1f, " m/s");

        Def = CustomItemRegistry.Register(new CustomItemDef
        {
            Id = "grapple",
            TagOverride = "calimods_grapple", // tag used before the framework: keeps hooks in existing saves/worlds
            DisplayName = DisplayName,
            Enabled = () => Feature.IsOn(),
            Price = () => Price.Value,
            StockPerSession = () => StockPerSession.Value,
            BaseItemOverride = () => BaseItem.Value,
            Icon = () => HookVisuals.Icon,
            BuildModel = parent => HookVisuals.BuildModel(parent),
            GroundModelRotation = new UnityEngine.Vector3(90f, 0f, 0f), // lying on its side
            GroundModelScale = GrapplingHookSettings.WorldModelScale,
            StorePreviewRotation = GrapplingHookSettings.StorePreviewRotation,
            Reviews = new List<ItemReview>
            {
                new() { review = "Got onto the roof in five seconds. The owner took a bit longer to notice.", stars = 5 },
                new() { review = "Works great, as long as you remember to let go before the police arrive.", stars = 4 },
                new() { review = "The rope is shorter than my ambitions.", stars = 3 },
            },
        });

        Price.SettingChanged += (_, _) => CustomItemRegistry.ApplyPrice(Def);
        Feature.Enabled.SettingChanged += (_, _) => CustomItemStore.RefreshButtons(Def);

        GrappleController.CreateHost();
    }
}
