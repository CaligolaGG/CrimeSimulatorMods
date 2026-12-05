using System.Collections.Generic;
using BepInEx.Configuration;
using CaliMods.Core;
using HarmonyLib;
using UnityEngine;

namespace CaliMods.Features.StoreSearch;

/// <summary>
/// "Store search": a search box over the computer's Store page that filters the item buttons by name.
/// The computer is a 3D monitor seen through its own camera, with no text field to reuse, so the box is an
/// IMGUI field drawn at the top of the screen (above the monitor) while the Store page is visible.
/// Filtering = SetActive on the <c>ShopButton</c> GameObjects (the list's layout group reflows); each
/// button's own active state is remembered and restored when the query is cleared or the store closes.
/// While the box has focus, Rewired's "Next camera"/"Prev camera" (A/D: switch monitor) and "Escape"
/// (leave the computer) are suppressed so typing doesn't trigger them; Escape just unfocuses the box.
/// </summary>
[HarmonyPatch]
internal sealed class StoreSearchFeature : MonoBehaviour
{
    private const string ControlName = "CaliMods_StoreSearch";
    private const float RefHeight = 1080f;

    internal static ModFeature Feature;
    private static StoreSearchFeature _host;
    private static bool _typing;

    private ComputerStore _store;
    private string _query = "";
    private string _applied = "";
    private readonly Dictionary<ShopButton, bool> _originalActive = new();
    private GUIStyle _boxStyle, _fieldStyle, _labelStyle, _clearStyle;
    private Texture2D _bg, _fieldBg;

    internal static void Register(ConfigFile config)
    {
        Feature = FeatureRegistry.Register(config, "Store search",
            "Adds a search box above the computer's Store page to filter the items by name.");
        var go = new GameObject("CaliMods_StoreSearch") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        _host = go.AddComponent<StoreSearchFeature>();
        Feature.Enabled.SettingChanged += (_, _) => { if (_host != null) _host.ResetFilter(); };
    }

    /// <summary>The Store page currently shown on an active computer, or null.</summary>
    private static ComputerStore VisibleStore()
    {
        var computer = Computer.Instance;
        if (computer == null || !computer.computerActive)
            return null;
        var store = computer.GetComponentInChildren<ComputerStore>(false);
        return store != null && store.isActiveAndEnabled && store.mainPage != null && store.mainPage.activeInHierarchy
            ? store : null;
    }

    private void Update() => PatchGuard.Run("Store search", () =>
    {
        var store = Feature.IsOn() ? VisibleStore() : null;
        if (store != _store)
        {
            ResetFilter();
            _store = store;
        }
        if (_store == null)
            _typing = false;
        else if (_query != _applied)
            ApplyFilter();
    });

    private void ApplyFilter()
    {
        _applied = _query;
        string q = _query.Trim();
        foreach (var button in _store.GetComponentsInChildren<ShopButton>(true))
        {
            if (button == null || button.assignedItem == null)
                continue;
            if (!_originalActive.ContainsKey(button))
                _originalActive[button] = button.gameObject.activeSelf;
            bool wasActive = _originalActive[button];
            bool match = q.Length == 0 || ItemName(button).IndexOf(q, System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (button.gameObject.activeSelf != (wasActive && match))
                button.gameObject.SetActive(wasActive && match);
        }
        if (q.Length == 0)
            _originalActive.Clear();
        if (_store.itemScrollRect != null)
            _store.itemScrollRect.verticalNormalizedPosition = 1f;
    }

    private static string ItemName(ShopButton b)
    {
        string name = b.itemNameTxt != null && !string.IsNullOrEmpty(b.itemNameTxt.text) ? b.itemNameTxt.text : b.assignedItem.GetItemName();
        return System.Text.RegularExpressions.Regex.Replace(name, "<.*?>", ""); // strip rich-text color tags
    }

    private void ResetFilter()
    {
        foreach (var kv in _originalActive)
            if (kv.Key != null && kv.Key.gameObject.activeSelf != kv.Value)
                kv.Key.gameObject.SetActive(kv.Value);
        _originalActive.Clear();
        _query = _applied = "";
        _typing = false;
    }

    private void OnGUI()
    {
        if (_store == null || !Feature.IsOn())
            return;
        EnsureStyles();
        float scale = Screen.height / RefHeight;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
        float screenW = Screen.width / scale;

        const float w = 560f, h = 56f;
        var box = new Rect((screenW - w) / 2f, 18f, w, h);
        GUI.Box(box, GUIContent.none, _boxStyle);
        GUI.Label(new Rect(box.x + 14f, box.y + 12f, 90f, 32f), "Search", _labelStyle);

        var e = Event.current;
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && GUI.GetNameOfFocusedControl() == ControlName)
        {
            GUI.FocusControl(null);
            e.Use();
        }

        GUI.SetNextControlName(ControlName);
        _query = GUI.TextField(new Rect(box.x + 100f, box.y + 10f, w - 160f, 36f), _query ?? "", 40, _fieldStyle);
        if (_query.Length > 0 && GUI.Button(new Rect(box.x + w - 52f, box.y + 10f, 38f, 36f), "X", _clearStyle))
        {
            _query = "";
            GUI.FocusControl(null);
        }
        _typing = GUI.GetNameOfFocusedControl() == ControlName;
    }

    // While typing in the box, don't let the keys switch monitor (A/D) or leave the computer (Escape).
    [HarmonyPrefix, HarmonyPatch(typeof(Rewired.Player), nameof(Rewired.Player.GetButtonDown), typeof(string))]
    private static bool BeforeGetButtonDown(string actionName, ref bool __result)
    {
        if (!_typing || (actionName != "Next camera" && actionName != "Prev camera" && actionName != "Escape"))
            return true;
        __result = false;
        return false;
    }

    private void EnsureStyles()
    {
        if (_boxStyle != null)
            return;
        _bg = MakeTex(new Color(0.05f, 0.07f, 0.12f, 0.92f));
        _fieldBg = MakeTex(new Color(0.14f, 0.18f, 0.27f, 1f));
        _boxStyle = new GUIStyle(GUI.skin.box) { normal = { background = _bg } };
        _labelStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
        _fieldStyle = new GUIStyle(GUI.skin.textField) { fontSize = 22, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 10, 4, 4) };
        _fieldStyle.normal.background = _fieldStyle.hover.background = _fieldStyle.focused.background = _fieldStyle.active.background = _fieldBg;
        _fieldStyle.normal.textColor = _fieldStyle.hover.textColor = _fieldStyle.focused.textColor = _fieldStyle.active.textColor = Color.white;
        _clearStyle = new GUIStyle(GUI.skin.button) { fontSize = 20 };
        _clearStyle.normal.background = _clearStyle.hover.background = _clearStyle.active.background = _fieldBg;
        _clearStyle.normal.textColor = _clearStyle.hover.textColor = Color.white;
    }

    private static Texture2D MakeTex(Color c)
    {
        var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }
}
