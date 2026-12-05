using CaliMods.Core.CustomItems;
using UnityEngine;

namespace CaliMods.Features.GrapplingHook;

/// <summary>
/// Procedural visuals for the grappling hook (the game has no hook asset): the hook model (primitives),
/// the rope (a stretched cylinder) and the hotbar icon. Materials, parts, sizing and icon drawing come from
/// <see cref="ItemArt"/> (copies of a game material, so the shader is in the build).
/// </summary>
internal static class HookVisuals
{
    private static Sprite _icon;

    private static Material Metal => ItemArt.Material(GrapplingHookSettings.MetalColor, GrapplingHookSettings.MetalSmoothness, GrapplingHookSettings.MetalMetallic);
    private static Material Rope => ItemArt.Material(GrapplingHookSettings.RopeColor, GrapplingHookSettings.RopeSmoothness, 0f);

    /// <summary>Builds a hook (~0.3 m tall, prongs along +Y) under <paramref name="parent"/>, colliders removed.</summary>
    internal static GameObject BuildModel(Transform parent, int layer = -1)
    {
        var root = new GameObject("CaliMods_HookModel");
        if (parent != null) root.transform.SetParent(parent, false);
        var metal = Metal;

        ItemArt.Part(root, PrimitiveType.Sphere, new Vector3(0f, 0f, 0f), Vector3.zero, new Vector3(0.06f, 0.06f, 0.06f), metal);
        ItemArt.Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.13f, 0f), Vector3.zero, new Vector3(0.028f, 0.12f, 0.028f), metal);
        for (int i = 0; i < 3; i++)
        {
            float yaw = i * 120f;
            var dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            // Prong: tilted 50° outward from the shaft top, plus a short tip bent back down.
            ItemArt.Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.25f, 0f) + dir * 0.045f + Vector3.up * 0.02f,
                new Vector3(50f, yaw, 0f), new Vector3(0.022f, 0.06f, 0.022f), metal);
            ItemArt.Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.25f, 0f) + dir * 0.1f + Vector3.up * 0.035f,
                new Vector3(150f, yaw, 0f), new Vector3(0.018f, 0.03f, 0.018f), metal);
        }
        ItemArt.SetLayer(root, layer);
        return root;
    }

    /// <summary>A rope segment: a thin cylinder stretched between two points each frame.</summary>
    internal static GameObject BuildRope(int layer = -1)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        go.name = "CaliMods_HookRope";
        Object.Destroy(go.GetComponent<Collider>());
        var r = go.GetComponent<Renderer>();
        var rope = Rope;
        if (rope != null) r.sharedMaterial = rope;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (layer >= 0) go.layer = layer;
        return go;
    }

    internal static void StretchRope(GameObject rope, Vector3 from, Vector3 to)
    {
        float thickness = GrapplingHookSettings.RopeThickness;
        var d = to - from;
        float len = d.magnitude;
        if (len < 0.001f) { rope.SetActive(false); return; }
        if (!rope.activeSelf) rope.SetActive(true);
        rope.transform.position = from + d * 0.5f;
        rope.transform.rotation = Quaternion.FromToRotation(Vector3.up, d / len);
        rope.transform.localScale = new Vector3(thickness, len * 0.5f, thickness); // cylinder mesh is 2 units tall
    }

    /// <summary>128×128 hotbar icon: rope + shaft + three prongs, light gray on transparent.</summary>
    internal static Sprite Icon
    {
        get
        {
            if (_icon != null) return _icon;
            var c = new ItemArt.Canvas(128);
            var ink = new Color32(235, 235, 235, 255);
            var rope = new Color32(205, 170, 120, 255);
            for (float t = 0f; t <= 1f; t += 0.002f)                      // wavy rope to the eye
                c.Disc(14f + t * 46f + Mathf.Sin(t * 12f) * 4f, 10f + t * 30f, 3.2f, rope);
            for (float a = 0f; a < Mathf.PI * 2f; a += 0.02f)             // eye
                c.Disc(64f + Mathf.Cos(a) * 8f, 44f + Mathf.Sin(a) * 8f, 1.75f, ink);
            c.Line(64f, 52f, 64f, 92f, 5f, ink);                          // shaft
            c.Line(64f, 92f, 34f, 112f, 4.5f, ink);                       // left prong
            c.Line(34f, 112f, 30f, 100f, 4f, ink);
            c.Line(64f, 92f, 94f, 112f, 4.5f, ink);                       // right prong
            c.Line(94f, 112f, 98f, 100f, 4f, ink);
            c.Line(64f, 92f, 64f, 120f, 4.5f, ink);                       // middle prong
            _icon = c.ToSprite("CaliMods_HookIcon");
            return _icon;
        }
    }
}
