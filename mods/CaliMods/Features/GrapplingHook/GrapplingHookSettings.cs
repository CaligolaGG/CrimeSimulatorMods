using System.ComponentModel;
using UnityEngine;

namespace CaliMods.Features.GrapplingHook;

/// <summary>
/// Tuning values for the grappling hook. Change them here and rebuild.
/// The "Default..." values are only the starting values of the settings shown in the Custom Mods window
/// (Items &amp; abilities → Grappling hook); once a player has a config file, the window/config values win.
/// Distances are in meters, speeds in m/s, sizes are multipliers of the model's natural size (~0.3 m tall).
/// </summary>
internal static class GrapplingHookSettings
{
    // --- Defaults of the Custom Mods window settings ---

    [Description("Default store price (credits).")]
    public static int DefaultPrice = 450;

    [Description("Default number of hooks you can buy per game session (0 = unlimited).")]
    public static int DefaultStockPerSession = 3;

    [Description("Default durability: uses before a hook breaks (0 = never). One use = one shot that held; " +
                 "each use adds 100/uses % wear (times the tool-wear skill multiplier), applied when letting go.")]
    public static int DefaultUses = 10;

    [Description("Default range: how far the hook can be shot (m).")]
    public static float DefaultRange = 20f;

    [Description("Default speed when climbing up/down the rope (m/s).")]
    public static float DefaultClimbSpeed = 2.5f;

    [Description("Default speed of WASD movement while hanging (m/s).")]
    public static float DefaultSwingSpeed = 1.5f;

    // --- Hanging ---

    [Description("Height of the rope's attachment above the player's feet (m).")]
    public static float HandHeight = 1.45f;

    [Description("Shortest rope you can climb to (m from the hook).")]
    public static float MinRopeLength = 0.6f;

    [Description("Downward pull while hanging (m/s): swings you back under the hook when you stop pressing WASD.")]
    public static float FallSpeed = 5f;

    [Description("Upward speed given when letting go with Jump (to hop over a window sill).")]
    public static float JumpUpImpulse = 4.5f;

    [Description("Forward speed given when letting go with Jump.")]
    public static float JumpForwardImpulse = 2.5f;

    [Description("Gap kept between the player's capsule and walls while moving on the rope (m).")]
    public static float CollisionSkin = 0.03f;

    // --- Visuals ---

    [Description("Size of the hook stuck in the wall and of a hook lying on the ground (1 = ~0.3 m tall).")]
    public static float WorldModelScale = 1f;

    [Description("Size of the hook held in first person.")]
    public static float HandModelScale = 0.7f;

    [Description("Size of the held hook while hanging (smaller, so it doesn't block the view).")]
    public static float HandModelScaleWhileHanging = 0.45f;

    [Description("Position of the held hook relative to the camera (right, up, forward; m).")]
    public static Vector3 HandModelOffset = new(0.22f, -0.22f, 0.45f);

    [Description("Rotation of the held hook relative to the camera (degrees).")]
    public static Vector3 HandModelRotation = new(-60f, 0f, 0f);

    [Description("Rope thickness (m).")]
    public static float RopeThickness = 0.018f;

    [Description("Color of the hook's metal.")]
    public static Color MetalColor = new(0.32f, 0.33f, 0.36f);

    [Description("Smoothness of the hook's metal (0 = matte, 1 = mirror).")]
    public static float MetalSmoothness = 0.35f;

    [Description("Metallic look of the hook (0 = plastic, 1 = full metal).")]
    public static float MetalMetallic = 0.6f;

    [Description("Smoothness of the rope (0 = matte).")]
    public static float RopeSmoothness = 0.05f;

    [Description("Color of the rope.")]
    public static Color RopeColor = new(0.55f, 0.42f, 0.25f);

    [Description("Rotation of the 3D preview in the store (degrees).")]
    public static Vector3 StorePreviewRotation = new(-25f, 35f, -20f);
}
