using System.ComponentModel;
using UnityEngine;

namespace CaliMods.Features.DistractingDevice;

/// <summary>
/// Tuning values for the distracting device. Change them here and rebuild.
/// The "Default..." values are only the starting values of the settings in the Custom Mods window
/// (Items &amp; abilities → Distracting device); once a player has a config file, the window/config values win.
/// </summary>
internal static class DistractingDeviceSettings
{
    // --- Defaults of the Custom Mods window settings ---

    [Description("Default store price (credits).")]
    public static int DefaultPrice = 350;

    [Description("Default number of devices you can buy per game session (0 = unlimited).")]
    public static int DefaultStockPerSession = 3;

    [Description("Default radius (m) in which NPCs hear the device and come to look.")]
    public static float DefaultHearingRange = 15f;

    [Description("Default number of NPCs that come to look (nearest first; 0 = everyone in range).")]
    public static int DefaultMaxNpcs = 3;

    [Description("Default seconds the device beeps each time you trigger it.")]
    public static float DefaultBeepSeconds = 6f;

    [Description("Skill needed to buy and use it, matched on the skill's id/name (\"advanced\" + \"electronic\"). Set an exact skill id in the config (RequiredSkillId) if the automatic match is wrong; the log lists every skill.")]
    public static string SkillKeyword = "electronic";

    // --- Placing ---

    [Description("How far you can reach to place it (m).")]
    public static float PlaceDistance = 3f;

    [Description("Gap between the device and the surface it's stuck to (m).")]
    public static float SurfaceOffset = 0.012f;

    // --- NPCs ---

    [Description("An NPC has found the device when it's this close, horizontally (m).")]
    public static float FoundDistance = 2f;

    [Description("...and at most this far above/below it (m): devices high on a wall are found from below.")]
    public static float FoundHeight = 2.6f;

    [Description("Seconds the NPC looks at the device before smashing it.")]
    public static float SmashDelay = 1.5f;

    [Description("An NPC that hasn't found the device after this many seconds gives up.")]
    public static float GiveUpSeconds = 45f;

    // --- Sound ---

    [Description("Beep volume (0-1).")]
    public static float Volume = 0.45f;

    [Description("Beep tones (Hz): high, then low.")]
    public static float ToneHigh = 2300f, ToneLow = 1600f;

    // --- First-person models ---

    [Description("Size of the device in your hand.")]
    public static float HandDeviceScale = 0.9f;

    [Description("Size of the remote in your hand.")]
    public static float HandRemoteScale = 1.3f;

    [Description("Held model position relative to the camera (right, up, forward; m).")]
    public static Vector3 HandOffset = new(0.24f, -0.24f, 0.42f);

    [Description("Held device rotation relative to the camera (deg): tilted towards you.")]
    public static Vector3 HandDeviceRotation = new(-60f, 0f, 0f);

    [Description("Held remote rotation relative to the camera (deg).")]
    public static Vector3 HandRemoteRotation = new(-70f, -20f, 0f);

    [Description("How far the remote moves forward when you press it (m).")]
    public static float RemotePressKick = 0.03f;

    // --- Visuals ---

    [Description("Size of the device on the ground / on walls (1 = natural size, ~0.2 m wide).")]
    public static float GroundModelScale = 1f;

    public static Color CasingColor = new(0.24f, 0.27f, 0.19f);
    public static Color RimColor = new(0.12f, 0.12f, 0.12f);
    public static Color GrilleColor = new(0.06f, 0.06f, 0.06f);
    public static Color LedColor = new(0.95f, 0.1f, 0.08f);
    public static Color RemoteColor = new(0.1f, 0.1f, 0.11f);
    public static Color ButtonColor = new(0.85f, 0.15f, 0.1f);
    public static Color RingColor = new(0.75f, 0.75f, 0.78f);

    [Description("Rotation of the 3D preview in the store (deg).")]
    public static Vector3 StorePreviewRotation = new(-35f, 30f, 0f);
}
