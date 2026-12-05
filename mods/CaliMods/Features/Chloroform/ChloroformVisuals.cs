using CaliMods.Core.CustomItems;
using UnityEngine;

namespace CaliMods.Features.Chloroform;

/// <summary>Procedural chloroform art: brown glass bottle with white cap and label, plus a folded cloth; hotbar icon.</summary>
internal static class ChloroformVisuals
{
    private static Sprite _icon;

    /// <summary>Bottle (~0.2 m, standing on its base at the origin, +Y up) with a cloth hanging at its side.</summary>
    internal static GameObject BuildModel(Transform parent)
    {
        var root = new GameObject("CaliMods_ChloroformModel");
        if (parent != null) root.transform.SetParent(parent, false);
        var glass = ItemArt.Material(ChloroformSettings.GlassColor, 0.85f, 0.1f);
        var cap = ItemArt.Material(ChloroformSettings.CapColor, 0.3f, 0f);
        var label = ItemArt.Material(ChloroformSettings.LabelColor, 0.1f, 0f);
        var cloth = ItemArt.Material(ChloroformSettings.ClothColor, 0.05f, 0f);

        ItemArt.Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.065f, 0f), Vector3.zero, new Vector3(0.07f, 0.065f, 0.07f), glass);   // body
        ItemArt.Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.065f, 0f), Vector3.zero, new Vector3(0.072f, 0.03f, 0.072f), label);  // label band
        ItemArt.Part(root, PrimitiveType.Sphere, new Vector3(0f, 0.13f, 0f), Vector3.zero, new Vector3(0.07f, 0.04f, 0.07f), glass);       // shoulder
        ItemArt.Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.155f, 0f), Vector3.zero, new Vector3(0.028f, 0.018f, 0.028f), glass); // neck
        ItemArt.Part(root, PrimitiveType.Cylinder, new Vector3(0f, 0.18f, 0f), Vector3.zero, new Vector3(0.036f, 0.014f, 0.036f), cap);    // cap
        ItemArt.Part(root, PrimitiveType.Cube, new Vector3(0.06f, 0.07f, 0f), new Vector3(0f, 0f, 8f), new Vector3(0.012f, 0.11f, 0.08f), cloth); // cloth
        return root;
    }

    internal static Sprite Icon
    {
        get
        {
            if (_icon != null) return _icon;
            var c = new ItemArt.Canvas(128);
            var glass = new Color32(150, 92, 45, 255);
            var light = new Color32(235, 235, 235, 255);
            var label = new Color32(245, 240, 220, 255);
            c.Rect(56, 92, 72, 104, light);        // cap
            c.Rect(59, 80, 69, 92, glass);         // neck
            c.Disc(64, 70, 22, glass);             // shoulder
            c.Rect(42, 18, 86, 70, glass);         // body
            c.Rect(42, 34, 86, 54, label);         // label
            c.Line(50, 44, 78, 44, 3, new Color32(120, 70, 40, 255));
            c.Rect(90, 20, 106, 72, light);        // cloth
            c.Line(90, 72, 106, 66, 3, new Color32(200, 200, 200, 255));
            _icon = c.ToSprite("CaliMods_ChloroformIcon");
            return _icon;
        }
    }
}
