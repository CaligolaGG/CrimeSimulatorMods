using CaliMods.Core.CustomItems;
using UnityEngine;

namespace CaliMods.Features.DistractingDevice;

/// <summary>Procedural art: the round device (landmine-like disc with a speaker grille and LED), the remote, the icon and the beep sound.</summary>
internal static class DistractingDeviceVisuals
{
    private static Sprite _icon;
    private static AudioClip _beep;

    /// <summary>Device: a ~0.2 m disc lying on its base at the origin, +Y = the face (away from the surface it's stuck to).</summary>
    internal static GameObject BuildDevice(Transform parent)
    {
        var root = new GameObject("CaliMods_DistractorModel");
        if (parent != null) root.transform.SetParent(parent, false);
        var casing = ItemArt.Material(DistractingDeviceSettings.CasingColor, 0.25f, 0.2f);
        var rim = ItemArt.Material(DistractingDeviceSettings.RimColor, 0.3f, 0.3f);
        var grille = ItemArt.Material(DistractingDeviceSettings.GrilleColor, 0.1f, 0f);
        var led = ItemArt.Material(DistractingDeviceSettings.LedColor, 0.9f, 0f);

        ItemArt.Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.018f, 0f), Vector3.zero, new Vector3(0.2f, 0.018f, 0.2f), casing);   // body
        ItemArt.Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.004f, 0f), Vector3.zero, new Vector3(0.21f, 0.004f, 0.21f), rim);    // base rim
        ItemArt.Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.04f, 0f), Vector3.zero, new Vector3(0.11f, 0.006f, 0.11f), rim);     // top ring
        ItemArt.Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.044f, 0f), Vector3.zero, new Vector3(0.085f, 0.004f, 0.085f), grille); // speaker
        for (int i = -1; i <= 1; i++) // grille slots
            ItemArt.Part(root, PrimitiveType.Cube, new Vector3(i * 0.022f, 0.047f, 0f), Vector3.zero, new Vector3(0.006f, 0.002f, 0.06f), rim);
        ItemArt.Part(root, PrimitiveType.Sphere, new Vector3(0.07f, 0.038f, 0f), Vector3.zero, new Vector3(0.014f, 0.01f, 0.014f), led); // LED
        return root;
    }

    /// <summary>Remote: a small key fob (~0.07 m), buttons on +Y, key ring towards +Z.</summary>
    internal static GameObject BuildRemote(Transform parent)
    {
        var root = new GameObject("CaliMods_DistractorRemote");
        if (parent != null) root.transform.SetParent(parent, false);
        var body = ItemArt.Material(DistractingDeviceSettings.RemoteColor, 0.5f, 0.1f);
        var button = ItemArt.Material(DistractingDeviceSettings.ButtonColor, 0.6f, 0f);
        var ring = ItemArt.Material(DistractingDeviceSettings.RingColor, 0.8f, 0.9f);
        var led = ItemArt.Material(DistractingDeviceSettings.LedColor, 0.9f, 0f);

        ItemArt.Part(root, PrimitiveType.Cube, new Vector3(0f, 0f, 0f), Vector3.zero, new Vector3(0.034f, 0.014f, 0.06f), body);
        ItemArt.Part(root, PrimitiveType.Sphere, new Vector3(0f, 0f, 0.03f), Vector3.zero, new Vector3(0.034f, 0.014f, 0.022f), body);   // rounded top
        ItemArt.Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.008f, -0.008f), Vector3.zero, new Vector3(0.018f, 0.003f, 0.018f), button); // big button
        ItemArt.Part(root, PrimitiveType.Sphere, new Vector3(0f, 0.007f, 0.022f), Vector3.zero, new Vector3(0.005f, 0.003f, 0.005f), led);
        ItemArt.Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.052f), new Vector3(0f, 0f, 90f), new Vector3(0.022f, 0.002f, 0.022f), ring); // key ring
        return root;
    }

    internal static Sprite Icon
    {
        get
        {
            if (_icon != null) return _icon;
            var c = new ItemArt.Canvas(128);
            var casing = new Color32(80, 90, 60, 255);
            var dark = new Color32(30, 30, 30, 255);
            var red = new Color32(235, 40, 30, 255);
            c.Disc(56, 60, 42, dark);      // rim
            c.Disc(56, 60, 38, casing);    // body
            c.Disc(56, 60, 20, dark);      // speaker
            for (int i = -1; i <= 1; i++) c.Line(48 + i * 8 + 8, 48, 48 + i * 8 + 8, 72, 3, new Color32(70, 70, 70, 255));
            c.Disc(84, 60, 4, red);        // LED
            // Sound waves
            c.Line(102, 84, 112, 94, 4, new Color32(255, 220, 120, 255));
            c.Line(106, 70, 120, 72, 4, new Color32(255, 220, 120, 255));
            c.Line(102, 100, 106, 114, 4, new Color32(255, 220, 120, 255));
            _icon = c.ToSprite("CaliMods_DistractorIcon");
            return _icon;
        }
    }

    /// <summary>One loop of the beep: high chirp, short gap, low chirp, pause (~0.75 s).</summary>
    internal static AudioClip Beep
    {
        get
        {
            if (_beep != null) return _beep;
            const int rate = 44100;
            float[] parts = { 0.13f, 0.06f, 0.13f, 0.43f }; // high, gap, low, pause
            int total = 0;
            foreach (var p in parts) total += (int)(p * rate);
            var data = new float[total];
            int i = 0;
            for (int part = 0; part < parts.Length; part++)
            {
                int n = (int)(parts[part] * rate);
                float freq = part == 0 ? DistractingDeviceSettings.ToneHigh : part == 2 ? DistractingDeviceSettings.ToneLow : 0f;
                for (int k = 0; k < n; k++, i++)
                {
                    if (freq <= 0f) { data[i] = 0f; continue; }
                    float t = k / (float)rate;
                    float env = Mathf.Clamp01(k / (0.005f * rate)) * Mathf.Clamp01((n - k) / (0.01f * rate)); // no clicks
                    // Square-ish wave (sine + odd harmonics) for an electronic sound.
                    float w = Mathf.Sin(2f * Mathf.PI * freq * t) + 0.3f * Mathf.Sin(6f * Mathf.PI * freq * t) + 0.15f * Mathf.Sin(10f * Mathf.PI * freq * t);
                    data[i] = 0.6f * env * w;
                }
            }
            _beep = AudioClip.Create("CaliMods_DistractorBeep", total, 1, rate, false);
            _beep.SetData(data, 0);
            _beep.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return _beep;
        }
    }
}
