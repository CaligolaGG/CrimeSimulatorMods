using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using CaliMods.Core;

namespace CaliMods.Features.Rideables;

internal enum RideKind { None, Bike, Scooter }

/// <summary>
/// "Ridable bikes and scooters": tap E on a bike or scooter to ride it (W forward, S brake/reverse, A/D steer,
/// E to get off); holding E still picks it up. See <see cref="RideController"/> and <see cref="RideSettings"/>.
/// </summary>
internal static class RideablesFeature
{
    internal const string DisplayName = "Ridable bikes and scooters";

    internal static ModFeature Feature;
    internal static ConfigEntry<float> BikeMaxSpeed;
    internal static ConfigEntry<float> ScooterMaxSpeed;
    internal static ConfigEntry<float> Acceleration;
    internal static ConfigEntry<float> ScooterAcceleration;
    internal static ConfigEntry<float> SteerSpeed;
    internal static ConfigEntry<float> BikeReverseMaxSpeed, ScooterReverseMaxSpeed;
    internal static ConfigEntry<float> BikeReverseAcceleration, ScooterReverseAcceleration;
    internal static FeatureOption SoldInStore;
    internal static ConfigEntry<string> StoreSkillId;

    private static readonly Dictionary<Item, RideKind> Kinds = new();

    internal static void Register(ConfigFile config)
    {
        Feature = FeatureRegistry.Register(config, DisplayName,
            "Tap E on a bike or scooter to ride it in third person: W to go, S to brake and reverse, A/D to steer, " +
            "Space to hop, E to get off, mouse to look around. Holding E still picks it up like before.",
            section: FeatureRegistry.ItemsSection);

        BikeMaxSpeed = config.Bind(Feature.Name, "BikeMaxSpeed", RideSettings.DefaultBikeMaxSpeed,
            new ConfigDescription("Top speed of bikes (m/s).", new AcceptableValueRange<float>(2f, 25f)));
        ScooterMaxSpeed = config.Bind(Feature.Name, "ScooterMaxSpeed", RideSettings.DefaultScooterMaxSpeed,
            new ConfigDescription("Top speed of scooters (m/s).", new AcceptableValueRange<float>(2f, 25f)));
        Acceleration = config.Bind(Feature.Name, "Acceleration", RideSettings.DefaultAcceleration,
            new ConfigDescription("Bike acceleration (m/s²).", new AcceptableValueRange<float>(0.5f, 15f)));
        ScooterAcceleration = config.Bind(Feature.Name, "ScooterAcceleration", RideSettings.DefaultScooterAcceleration,
            new ConfigDescription("Scooter acceleration (m/s²).", new AcceptableValueRange<float>(0.5f, 25f)));
        SteerSpeed = config.Bind(Feature.Name, "SteerSpeed", RideSettings.DefaultSteerSpeed,
            new ConfigDescription("Steering speed (deg/s).", new AcceptableValueRange<float>(20f, 240f)));

        Feature.AddSlider(BikeMaxSpeed, "Bike top speed", "How fast bikes go (running is about 6 m/s).", 2f, 25f, 0.5f, " m/s");
        Feature.AddSlider(ScooterMaxSpeed, "Scooter top speed", "How fast scooters go.", 2f, 25f, 0.5f, " m/s");
        Feature.AddSlider(Acceleration, "Bike acceleration", "How quickly bikes pick up speed.", 0.5f, 15f, 0.5f, " m/s²");
        Feature.AddSlider(ScooterAcceleration, "Scooter acceleration", "How quickly scooters pick up speed.", 0.5f, 25f, 0.5f, " m/s²");
        BikeReverseMaxSpeed = config.Bind(Feature.Name, "BikeReverseMaxSpeed", RideSettings.DefaultBikeReverseMaxSpeed,
            new ConfigDescription("Top reverse speed of bikes (m/s).", new AcceptableValueRange<float>(0.5f, 10f)));
        ScooterReverseMaxSpeed = config.Bind(Feature.Name, "ScooterReverseMaxSpeed", RideSettings.DefaultScooterReverseMaxSpeed,
            new ConfigDescription("Top reverse speed of scooters (m/s).", new AcceptableValueRange<float>(0.5f, 10f)));
        BikeReverseAcceleration = config.Bind(Feature.Name, "BikeReverseAcceleration", RideSettings.DefaultBikeReverseAcceleration,
            new ConfigDescription("Reverse acceleration of bikes (m/s²).", new AcceptableValueRange<float>(0.5f, 15f)));
        ScooterReverseAcceleration = config.Bind(Feature.Name, "ScooterReverseAcceleration", RideSettings.DefaultScooterReverseAcceleration,
            new ConfigDescription("Reverse acceleration of scooters (m/s²).", new AcceptableValueRange<float>(0.5f, 15f)));
        Feature.AddSlider(BikeReverseMaxSpeed, "Bike reverse speed", "Top speed going backwards (S once stopped).", 0.5f, 10f, 0.1f, " m/s");
        Feature.AddSlider(ScooterReverseMaxSpeed, "Scooter reverse speed", "Top speed going backwards (S once stopped).", 0.5f, 10f, 0.1f, " m/s");
        Feature.AddSlider(BikeReverseAcceleration, "Bike reverse acceleration", "How quickly bikes pick up speed backwards.", 0.5f, 15f, 0.5f, " m/s²");
        Feature.AddSlider(ScooterReverseAcceleration, "Scooter reverse acceleration", "How quickly scooters pick up speed backwards.", 0.5f, 15f, 0.5f, " m/s²");
        Feature.AddSlider(SteerSpeed, "Steering", "How fast A/D turn you.", 20f, 240f, 5f, "°/s");

        SoldInStore = Feature.AddOption(config, "SoldInStore", "Sold in the store",
            "Buy the bike and the scooter in the computer Store (needs the first agility skill).");
        StoreSkillId = config.Bind(Feature.Name, "StoreSkillId", "",
            "Advanced: exact id of the skill needed to buy them (empty = automatic: the first agility skill; every skill id is listed in the log).");
        SoldInStore.Value.SettingChanged += (_, _) => RideStore.Refresh();
        Feature.Enabled.SettingChanged += (_, _) => RideStore.Refresh();

        RideController.CreateHost();
    }

    /// <summary>Bike, scooter or none (two-handed carried items whose name/prefabs match the keywords; cached).</summary>
    internal static RideKind KindOf(Item item)
    {
        if (item == null) return RideKind.None;
        if (Kinds.TryGetValue(item, out var kind)) return kind;
        kind = RideKind.None;
        if (item.hasToBeCarried && item.itemDropPrefab != null)
        {
            string text = string.Join(" ", new[]
            {
                item.itemName, item.name, item.itemDropPrefab.name,
                item.itemHoldingPrefab != null ? item.itemHoldingPrefab.name : "",
            }.Where(s => !string.IsNullOrEmpty(s))).ToLowerInvariant();
            if (!RideSettings.ExcludeKeywords.Any(text.Contains))
            {
                if (RideSettings.ScooterKeywords.Any(text.Contains)) kind = RideKind.Scooter;
                else if (RideSettings.BikeKeywords.Any(text.Contains)) kind = RideKind.Bike;
            }
            if (kind != RideKind.None)
                Plugin.Log.LogInfo($"{DisplayName}: '{item.itemName}' (prefab '{item.itemDropPrefab.name}') is ridable as a {kind}.");
        }
        Kinds[item] = kind;
        return kind;
    }

    internal static float ReverseMaxSpeed(RideKind kind) => kind == RideKind.Scooter ? ScooterReverseMaxSpeed.Value : BikeReverseMaxSpeed.Value;

    internal static float ReverseAccelerationFor(RideKind kind) => kind == RideKind.Scooter ? ScooterReverseAcceleration.Value : BikeReverseAcceleration.Value;

    internal static float AccelerationFor(RideKind kind) => kind == RideKind.Scooter ? ScooterAcceleration.Value : Acceleration.Value;

    internal static float MaxSpeed(RideKind kind) => kind == RideKind.Scooter ? ScooterMaxSpeed.Value : BikeMaxSpeed.Value;
}
