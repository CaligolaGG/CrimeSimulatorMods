using System.ComponentModel;
using UnityEngine;

namespace CaliMods.Features.Chloroform;

/// <summary>
/// Tuning values for the chloroform. Change them here and rebuild.
/// The "Default..." values are only the starting values of the settings in the Custom Mods window
/// (Items &amp; abilities → Chloroform); once a player has a config file, the window/config values win.
/// </summary>
internal static class ChloroformSettings
{
    // --- Defaults of the Custom Mods window settings ---

    [Description("Default store price (credits).")]
    public static int DefaultPrice = 300;

    [Description("Default number of bottles you can buy per game session (0 = unlimited).")]
    public static int DefaultStockPerSession = 3;

    [Description("Default number of uses before the bottle is empty (it breaks like a worn-out tool).")]
    public static int DefaultUses = 3;

    [Description("Default seconds the NPC is held (can't act, police call interrupted) before passing out.")]
    public static float DefaultHoldSeconds = 3f;

    [Description("Default knock-out duration as a fraction of the stun gun's (0.75 = 3/4).")]
    public static float DefaultKnockoutFraction = 0.75f;

    // --- Use ---

    [Description("Max distance between you and the NPC to use it (m).")]
    public static float MaxDistance = 2f;

    [Description("How far behind the NPC you must be: angle between the NPC's facing and the direction to you (deg). 180 = exactly behind; 110 = anywhere in the back ~140° arc.")]
    public static float MinAngleFromFacing = 110f;

    [Description("NPC animation while held: \"Scared\", \"Surprised\", \"Tazed\" (shaking) or \"Kneel\".")]
    public static string HeldAnimation = "Scared";

    [Description("NPC knock-out animation: 0 = falls down (knocked out), 1 = stun-gun fall.")]
    public static int KnockoutAnimation = 0;

    [Description("Stun gun knock-out multiplier the fraction applies to (the game's stun gun uses 1 = ~75 s).")]
    public static float StunGunKnockout = 1f;

    // --- First-person "animation" (the bottle and cloth pressed forward while holding the NPC) ---

    [Description("Size of the held bottle in first person.")]
    public static float HandModelScale = 0.8f;

    [Description("Rest position of the held bottle relative to the camera (right, up, forward; m).")]
    public static Vector3 HandRestOffset = new(0.24f, -0.26f, 0.42f);

    [Description("Rest rotation of the held bottle relative to the camera (deg).")]
    public static Vector3 HandRestRotation = new(-10f, -15f, 0f);

    [Description("Position of the bottle while pressing the cloth on the NPC (centre-low, forward; m).")]
    public static Vector3 HandPressOffset = new(0.02f, -0.18f, 0.55f);

    [Description("Rotation of the bottle while pressing (deg): tipped forward, cloth towards the face.")]
    public static Vector3 HandPressRotation = new(-70f, 0f, 0f);

    [Description("Seconds to move the bottle from rest to pressing (and back).")]
    public static float HandMoveSeconds = 0.25f;

    [Description("Strength of the struggle shake while pressing (m).")]
    public static float StruggleShake = 0.012f;

    // --- Visuals ---

    [Description("Size of a bottle lying on the ground (1 = natural size, ~0.2 m).")]
    public static float GroundModelScale = 1f;

    public static Color GlassColor = new(0.42f, 0.24f, 0.10f);
    public static Color CapColor = new(0.92f, 0.92f, 0.92f);
    public static Color LabelColor = new(0.95f, 0.93f, 0.85f);
    public static Color ClothColor = new(0.97f, 0.97f, 0.95f);

    [Description("Rotation of the 3D preview in the store (deg).")]
    public static Vector3 StorePreviewRotation = new(-15f, 30f, 0f);
}
