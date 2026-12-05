using System.Collections.Generic;
using BepInEx.Configuration;

namespace CaliMods.Core;

/// <summary>A toggle shown under a feature in the "Custom Mods" menu.</summary>
public sealed class FeatureOption
{
    public string Name;
    public string Description;
    public ConfigEntry<bool> Value;
}

/// <summary>A numeric setting shown as a slider under a feature in the "Custom Mods" menu.</summary>
public sealed class FeatureSlider
{
    public string Name;
    public string Description;
    public ConfigEntry<float> Value;
    public float Min;
    public float Max;
    /// <summary>Values snap to multiples of this (0 = no snapping).</summary>
    public float Step;
    /// <summary>Appended to the shown value, e.g. "%".</summary>
    public string Unit;
}

/// <summary>A whole-number setting shown as a text field under a feature; empty = 0.</summary>
public sealed class FeatureNumberField
{
    public string Name;
    public string Description;
    public ConfigEntry<int> Value;
    public int Min;
    public int Max;
    /// <summary>Shown before the field, e.g. "₡".</summary>
    public string Prefix;
    /// <summary>Text being edited (kept between frames so the field can be empty while typing).</summary>
    internal string EditText;
}

/// <summary>
/// One feature of the pack: a master toggle plus optional sub-options.
/// Values are BepInEx config entries (BepInEx/config/com.crimesimmods.calimods.cfg), saved on change.
/// </summary>
public sealed class ModFeature
{
    public string Name;
    public string Description;
    /// <summary>Heading the feature is listed under in the Custom Mods window.</summary>
    public string Section;
    public ConfigEntry<bool> Enabled;
    public readonly List<FeatureOption> Options = new();
    public readonly List<FeatureSlider> Sliders = new();

    /// <summary>Shows an existing float config entry as a slider (drawn after the toggles).</summary>
    public FeatureSlider AddSlider(ConfigEntry<float> entry, string name, string description,
        float min, float max, float step = 1f, string unit = "")
    {
        var slider = new FeatureSlider
        {
            Name = name, Description = description, Value = entry,
            Min = min, Max = max, Step = step, Unit = unit,
        };
        Sliders.Add(slider);
        return slider;
    }

    public readonly List<FeatureNumberField> NumberFields = new();

    /// <summary>Shows an existing int config entry as a digits-only text field (drawn after the sliders).</summary>
    public FeatureNumberField AddNumberField(ConfigEntry<int> entry, string name, string description,
        int min, int max, string prefix = "")
    {
        var field = new FeatureNumberField
        {
            Name = name, Description = description, Value = entry,
            Min = min, Max = max, Prefix = prefix,
        };
        NumberFields.Add(field);
        return field;
    }

    /// <summary>True when the feature and the given option (if any) are both on.</summary>
    public bool IsOn(FeatureOption option = null) => Enabled.Value && (option == null || option.Value.Value);

    public FeatureOption AddOption(ConfigFile config, string key, string name, string description, bool defaultValue = true)
    {
        var option = new FeatureOption
        {
            Name = name,
            Description = description,
            Value = config.Bind(Name, key, defaultValue, description),
        };
        Options.Add(option);
        return option;
    }
}

public static class FeatureRegistry
{
    public static readonly List<ModFeature> All = new();

    public const string GeneralSection = "General";
    public const string ItemsSection = "Items & abilities";

    /// <summary>Section names in the order their first feature was registered.</summary>
    public static List<string> Sections()
    {
        var sections = new List<string>();
        foreach (var f in All)
            if (!sections.Contains(f.Section))
                sections.Add(f.Section);
        return sections;
    }

    /// <summary>Creates a feature whose config section is <paramref name="name"/>.</summary>
    public static ModFeature Register(ConfigFile config, string name, string description, bool defaultEnabled = true,
        string section = GeneralSection)
    {
        var feature = new ModFeature
        {
            Name = name,
            Description = description,
            Section = section,
            Enabled = config.Bind(name, "Enabled", defaultEnabled, description),
        };
        All.Add(feature);
        return feature;
    }
}
