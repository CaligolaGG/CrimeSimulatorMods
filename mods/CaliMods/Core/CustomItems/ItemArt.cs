using System.Collections.Generic;
using UnityEngine;

namespace CaliMods.Core.CustomItems;

/// <summary>
/// Helpers to build procedural item art: models from primitives, materials copied from a game material
/// (built-in render pipeline: a game material's shader is guaranteed to be in the build), sizes independent
/// of the parent's scale, and simple icons drawn into textures. Everything is DontUnloadUnusedAsset.
/// </summary>
public static class ItemArt
{
    private static Material _source;
    private static readonly Dictionary<string, Material> Cache = new();

    /// <summary>Remembers a game material to copy (the first renderer's material under <paramref name="go"/>).</summary>
    public static void UseSourceFrom(GameObject go)
    {
        if (_source != null || go == null)
            return;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (r.sharedMaterial != null) { _source = r.sharedMaterial; return; }
        }
    }

    /// <summary>A flat-colored copy of the source material (cached per color/surface).</summary>
    public static Material Material(Color color, float smoothness, float metallic)
    {
        string key = $"{color}|{smoothness}|{metallic}";
        if (Cache.TryGetValue(key, out var cached) && cached != null)
            return cached;
        var src = _source;
        if (src == null)
        {
            var shader = Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Diffuse");
            if (shader == null) return null;
            src = new Material(shader);
        }
        var m = new Material(src) { hideFlags = HideFlags.DontUnloadUnusedAsset, name = "CaliMods_ItemArt" };
        foreach (var tex in new[] { "_MainTex", "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap", "_DetailAlbedoMap" })
            if (m.HasProperty(tex)) m.SetTexture(tex, null);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        m.DisableKeyword("_EMISSION");
        m.DisableKeyword("_METALLICGLOSSMAP");
        foreach (var gloss in new[] { "_Glossiness", "_Smoothness", "_GlossMapScale" })
            if (m.HasProperty(gloss)) m.SetFloat(gloss, smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        Cache[key] = m;
        return m;
    }

    /// <summary>Adds a primitive part (collider removed, no shadows) under <paramref name="root"/>.</summary>
    public static GameObject Part(GameObject root, PrimitiveType type, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(root.transform, false);
        go.transform.localPosition = pos;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = scale;
        var r = go.GetComponent<Renderer>();
        if (mat != null) r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    public static void SetLayer(GameObject root, int layer)
    {
        if (layer < 0) return;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = layer;
    }

    /// <summary>World size = <paramref name="size"/> × natural size, whatever the parent's scale (item prefab roots can be scaled).</summary>
    public static void SetSize(Transform model, float size)
    {
        var parent = model.parent;
        Vector3 ps = parent != null ? parent.lossyScale : Vector3.one;
        model.localScale = new Vector3(
            size / (Mathf.Abs(ps.x) > 1e-5f ? ps.x : 1f),
            size / (Mathf.Abs(ps.y) > 1e-5f ? ps.y : 1f),
            size / (Mathf.Abs(ps.z) > 1e-5f ? ps.z : 1f));
    }

    // --- Icons ---------------------------------------------------------------------------------------------

    public sealed class Canvas
    {
        public readonly int Size;
        public readonly Color32[] Pixels;
        public Canvas(int size) { Size = size; Pixels = new Color32[size * size]; }

        public void Disc(float cx, float cy, float r, Color32 c)
        {
            int x0 = Mathf.Max(0, (int)(cx - r - 1)), x1 = Mathf.Min(Size - 1, (int)(cx + r + 1));
            int y0 = Mathf.Max(0, (int)(cy - r - 1)), y1 = Mathf.Min(Size - 1, (int)(cy + r + 1));
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                if (d > r + 0.5f) continue;
                byte a = (byte)(Mathf.Clamp01(r + 0.5f - d) * c.a);
                ref var p = ref Pixels[y * Size + x];
                if (a > p.a) p = new Color32(c.r, c.g, c.b, a);
            }
        }

        public void Line(float x0, float y0, float x1, float y1, float width, Color32 c)
        {
            float len = Mathf.Max(1f, Vector2.Distance(new Vector2(x0, y0), new Vector2(x1, y1)));
            for (float t = 0f; t <= 1f; t += 0.5f / len)
                Disc(Mathf.Lerp(x0, x1, t), Mathf.Lerp(y0, y1, t), width * 0.5f, c);
        }

        public void Rect(float x0, float y0, float x1, float y1, Color32 c)
        {
            for (int y = Mathf.Max(0, (int)y0); y <= Mathf.Min(Size - 1, (int)y1); y++)
            for (int x = Mathf.Max(0, (int)x0); x <= Mathf.Min(Size - 1, (int)x1); x++)
                Pixels[y * Size + x] = c;
        }

        public Sprite ToSprite(string name)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontUnloadUnusedAsset, filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp, name = name,
            };
            tex.SetPixels32(Pixels);
            tex.Apply();
            var s = Sprite.Create(tex, new UnityEngine.Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f);
            s.hideFlags = HideFlags.DontUnloadUnusedAsset;
            s.name = name;
            return s;
        }
    }
}
