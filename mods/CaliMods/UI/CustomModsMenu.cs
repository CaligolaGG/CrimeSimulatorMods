using CaliMods.Core;
using UnityEngine;

namespace CaliMods.UI;

/// <summary>
/// The "Custom Mods" window: an IMGUI window drawn over the pause menu, listing every registered
/// feature with its toggle and sub-options. While it's open the pause menu's pages are hidden
/// (so clicks don't reach the buttons underneath); ESC / "Back" returns to the pause main page.
/// </summary>
internal sealed class CustomModsMenu : MonoBehaviour
{
    private const float RefHeight = 1080f;   // GUI is designed at 1080p and scaled to the screen
    private const float WindowWidth = 620f;

    private static CustomModsMenu _host;
    private static PauseMenu _menu;
    private static bool _open;
    private static bool _switchingPage;

    private Rect _window;
    private Vector2 _scroll, _cheatScroll;
    private GUIStyle _windowStyle, _titleStyle, _featureStyle, _descStyle, _optionStyle, _buttonStyle;
    private GUIStyle _optionLabelStyle, _sliderStyle, _sliderThumbStyle, _textFieldStyle, _sectionStyle;
    private Texture2D _bg, _buttonBg, _buttonHoverBg, _sliderBg, _thumbBg, _fieldBg;

    internal static void CreateHost()
    {
        if (_host != null)
            return;
        var go = new GameObject("CaliMods_CustomModsMenu");
        go.hideFlags = HideFlags.HideAndDontSave;
        DontDestroyOnLoad(go);
        _host = go.AddComponent<CustomModsMenu>();
    }

    internal static void Open(PauseMenu menu)
    {
        _menu = menu;
        _cheatPage = false;
        _cheatMessage = null;
        foreach (var feature in FeatureRegistry.All)  // show the saved values again
            foreach (var field in feature.NumberFields)
                field.EditText = null;
        _switchingPage = true;
        try { menu.ActivatePage(-1); } // hide the pause pages; the blur background stays
        finally { _switchingPage = false; }
        _open = true;
    }

    internal static void Close() => _open = false;

    private static bool _cheatPage;
    private static string _cheatMessage;
    private static float _cheatMessageUntil;

    internal static void OnPauseMenuPageChanged()
    {
        if (!_switchingPage)
            _open = false;
    }

    private static void BackToPauseMenu()
    {
        _open = false;
        if (_menu != null && _menu.player != null && _menu.player.pauseActive)
            _menu.ActivatePage(0);
    }

    private void Update()
    {
        // Safety net: the pause menu got closed or destroyed some other way (scene change, death...).
        if (_open && (_menu == null || !_menu.isActiveAndEnabled || _menu.player == null || !_menu.player.pauseActive))
            _open = false;
    }

    private void OnGUI()
    {
        if (!_open)
            return;

        EnsureStyles();
        float scale = Screen.height / RefHeight;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
        float screenW = Screen.width / scale;

        float height = Mathf.Min(RefHeight - 160f, 140f + (_cheatPage ? CheatsHeight() : FeaturesHeight()));
        _window = new Rect((screenW - WindowWidth) / 2f, (RefHeight - height) / 2f, WindowWidth, height);
        GUI.Box(_window, GUIContent.none, _windowStyle);
        GUILayout.BeginArea(new Rect(_window.x + 24f, _window.y + 18f, _window.width - 48f, _window.height - 36f));
        DrawContents();
        GUILayout.EndArea();
    }

    private void DrawContents()
    {
        if (_cheatPage)
        {
            DrawCheats();
            return;
        }
        GUILayout.Label("Custom Mods", _titleStyle);
        GUILayout.Label($"{MyPluginInfo.PLUGIN_NAME} v{MyPluginInfo.PLUGIN_VERSION}", _descStyle);
        GUILayout.Space(10f);

        _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));
        foreach (var section in FeatureRegistry.Sections())
        {
            GUILayout.Label(section, _sectionStyle);
            GUILayout.Space(4f);
            foreach (var feature in FeatureRegistry.All)
            {
                if (feature.Section == section)
                    DrawFeature(feature);
            }
            GUILayout.Space(10f);
        }
        GUILayout.EndScrollView();

        GUILayout.Space(6f);
        GUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        if (CheatRegistry.All.Count + CheatRegistry.Toggles.Count + CheatRegistry.Lists.Count > 0 && GUILayout.Button("Cheat menu", _buttonStyle, GUILayout.Width(180f), GUILayout.Height(40f)))
        {
            if (_menu != null) _menu.PlayClick();
            _cheatPage = true;
            _cheatMessage = null;
        }
        GUILayout.Space(16f);
        if (GUILayout.Button("Back", _buttonStyle, GUILayout.Width(160f), GUILayout.Height(40f)))
        {
            if (_menu != null) _menu.PlayClick();
            BackToPauseMenu();
        }
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
    }

    /// <summary>"Cheat menu" sub-page: one row per registered CheatAction ([name] [amount] [Add]).</summary>
    private void DrawCheats()
    {
        GUILayout.Label("Cheat menu", _titleStyle);
        GUILayout.Label("Changes are applied to the current game (synced in co-op like normal rewards).", _descStyle);
        GUILayout.Space(14f);

        _cheatScroll = GUILayout.BeginScrollView(_cheatScroll, GUILayout.ExpandHeight(true));
        foreach (var toggle in CheatRegistry.Toggles)
        {
            bool current = toggle.Get();
            bool wanted = GUILayout.Toggle(current, "  " + toggle.Name, _featureStyle);
            if (wanted != current)
            {
                if (_menu != null) _menu.PlayClick();
                PatchGuard.Run($"Cheat menu ({toggle.Name})", () => toggle.Set(wanted));
                _cheatMessage = $"{toggle.Name}: {(toggle.Get() ? "ON" : "OFF")}";
                _cheatMessageUntil = Time.unscaledTime + 4f;
            }
            GUILayout.Label(toggle.Description, _descStyle);
            GUILayout.Space(10f);
        }
        if (CheatRegistry.Toggles.Count > 0)
            GUILayout.Space(6f);

        foreach (var action in CheatRegistry.All)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(action.Name, _optionLabelStyle, GUILayout.Width(210f));
            string typed = GUILayout.TextField(action.EditText ?? "", 7, _textFieldStyle, GUILayout.Width(140f), GUILayout.Height(32f));
            if (typed != action.EditText)
            {
                var digits = new System.Text.StringBuilder();
                foreach (char c in typed)
                    if (char.IsDigit(c)) digits.Append(c);
                action.EditText = digits.ToString();
            }
            GUILayout.Space(10f);
            int.TryParse(action.EditText, out int amount);
            amount = Mathf.Clamp(amount, 0, action.Max);
            GUI.enabled = amount > 0;
            if (GUILayout.Button("Add", _buttonStyle, GUILayout.Width(90f), GUILayout.Height(32f)))
            {
                if (_menu != null) _menu.PlayClick();
                string result = null;
                PatchGuard.Run($"Cheat menu ({action.Name})", () => result = action.Run(amount));
                _cheatMessage = result ?? $"{action.Name} failed, see the log.";
                _cheatMessageUntil = Time.unscaledTime + 4f;
            }
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Label(action.Description, _descStyle);
            GUILayout.Space(10f);
        }

        foreach (var list in CheatRegistry.Lists)
            DrawCheatList(list);
        GUILayout.EndScrollView();

        if (_cheatMessage != null && Time.unscaledTime < _cheatMessageUntil)
            GUILayout.Label(_cheatMessage, _sectionStyle);

        GUILayout.Space(6f);
        GUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Back", _buttonStyle, GUILayout.Width(160f), GUILayout.Height(40f)))
        {
            if (_menu != null) _menu.PlayClick();
            _cheatPage = false;
        }
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
    }

    /// <summary>A collapsible list section: [+/- name], description, then one [label] [button] row per entry.</summary>
    private void DrawCheatList(CheatList list)
    {
        GUILayout.Space(4f);
        bool expanded = GUILayout.Toggle(list.Expanded, (list.Expanded ? "  [-] " : "  [+] ") + list.Name, _featureStyle);
        if (expanded != list.Expanded)
        {
            if (_menu != null) _menu.PlayClick();
            list.Expanded = expanded;
        }
        GUILayout.Label(list.Description, _descStyle);
        GUILayout.Space(6f);
        if (!list.Expanded)
            return;

        System.Collections.Generic.IList<CheatListEntry> entries = null;
        PatchGuard.Run($"Cheat menu ({list.Name})", () => entries = list.Entries());
        if (entries == null || entries.Count == 0)
        {
            GUILayout.Label(list.EmptyText, _optionLabelStyle);
            GUILayout.Space(10f);
            return;
        }
        foreach (var entry in entries)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Space(16f);
            GUILayout.Label(entry.Label, _optionLabelStyle, GUILayout.ExpandWidth(true));
            if (GUILayout.Button(list.ButtonText, _buttonStyle, GUILayout.Width(100f), GUILayout.Height(30f)))
            {
                if (_menu != null) _menu.PlayClick();
                string result = null;
                PatchGuard.Run($"Cheat menu ({list.Name})", () => result = entry.Run());
                _cheatMessage = result ?? $"{list.Name} failed, see the log.";
                _cheatMessageUntil = Time.unscaledTime + 4f;
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(2f);
        }
        GUILayout.Space(10f);
    }

    private static float CheatsHeight()
    {
        float h = 120f + CheatRegistry.All.Count * 80f + CheatRegistry.Toggles.Count * 90f;
        foreach (var list in CheatRegistry.Lists)
            h += 80f + (list.Expanded ? 600f : 0f); // capped by the screen; the page scrolls
        return h;
    }

    private void DrawFeature(ModFeature feature)
    {
        {
            bool on = GUILayout.Toggle(feature.Enabled.Value, "  " + feature.Name, _featureStyle);
            if (on != feature.Enabled.Value)
                feature.Enabled.Value = on;
            GUILayout.Label(feature.Description, _descStyle);

            GUI.enabled = feature.Enabled.Value;
            foreach (var option in feature.Options)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Space(28f);
                GUILayout.BeginVertical();
                bool v = GUILayout.Toggle(option.Value.Value, "  " + option.Name, _optionStyle);
                if (v != option.Value.Value)
                    option.Value.Value = v;
                GUILayout.Label(option.Description, _descStyle);
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
            }
            foreach (var slider in feature.Sliders)
                DrawSlider(slider);
            foreach (var field in feature.NumberFields)
                DrawNumberField(field);
            GUI.enabled = true;
            GUILayout.Space(14f);
        }
    }

    private void DrawNumberField(FeatureNumberField field)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Space(28f);
        GUILayout.BeginVertical();

        GUILayout.BeginHorizontal();
        GUILayout.Label(field.Name, _optionLabelStyle, GUILayout.Width(210f));
        if (!string.IsNullOrEmpty(field.Prefix))
            GUILayout.Label(field.Prefix, _optionLabelStyle, GUILayout.ExpandWidth(false));

        // Edit a string so the field can be empty while typing; empty = 0. The saved value is
        // shown again when the field isn't being edited (e.g. after reopening the window).
        if (field.EditText == null)
            field.EditText = field.Value.Value == 0 ? "" : field.Value.Value.ToString();
        string typed = GUILayout.TextField(field.EditText, 7, _textFieldStyle, GUILayout.Width(120f), GUILayout.Height(30f));
        if (typed != field.EditText)
        {
            var digits = new System.Text.StringBuilder();
            foreach (char c in typed)
                if (char.IsDigit(c))
                    digits.Append(c);
            field.EditText = digits.ToString();
            int value = field.EditText.Length == 0 ? 0 : int.Parse(field.EditText);
            int clamped = Mathf.Clamp(value, field.Min, field.Max);
            if (clamped != value)
                field.EditText = clamped == 0 ? "" : clamped.ToString();
            if (clamped != field.Value.Value)
                field.Value.Value = clamped; // BepInEx saves the config file on change
        }
        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();

        GUILayout.Label(field.Description, _descStyle);
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
    }

    private void DrawSlider(FeatureSlider slider)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Space(28f);
        GUILayout.BeginVertical();

        GUILayout.BeginHorizontal();
        GUILayout.Label(slider.Name, _optionLabelStyle, GUILayout.Width(210f));
        float value = GUILayout.HorizontalSlider(slider.Value.Value, slider.Min, slider.Max,
            _sliderStyle, _sliderThumbStyle, GUILayout.ExpandWidth(true), GUILayout.Height(22f));
        if (slider.Step > 0f)
            value = Mathf.Round(value / slider.Step) * slider.Step;
        value = Mathf.Clamp(value, slider.Min, slider.Max);
        GUILayout.Label($"{value:0.##}{slider.Unit}", _optionLabelStyle, GUILayout.Width(64f));
        GUILayout.EndHorizontal();
        if (!Mathf.Approximately(value, slider.Value.Value))
            slider.Value.Value = value; // BepInEx saves the config file on change

        GUILayout.Label(slider.Description, _descStyle);
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
    }

    private static float FeaturesHeight()
    {
        float h = 0f;
        foreach (var f in FeatureRegistry.All)
            h += 80f + f.Options.Count * 62f + f.Sliders.Count * 70f + f.NumberFields.Count * 74f;
        return h + 60f + FeatureRegistry.Sections().Count * 50f;
    }

    private void EnsureStyles()
    {
        if (_windowStyle != null)
            return;

        _bg = MakeTex(new Color(0.05f, 0.07f, 0.12f, 0.94f));
        _buttonBg = MakeTex(new Color(0.15f, 0.25f, 0.45f, 1f));
        _buttonHoverBg = MakeTex(new Color(0.22f, 0.36f, 0.62f, 1f));

        _windowStyle = new GUIStyle(GUI.skin.box) { normal = { background = _bg } };
        _titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
        _featureStyle = new GUIStyle(GUI.skin.toggle) { fontSize = 22, fontStyle = FontStyle.Bold };
        _featureStyle.normal.textColor = _featureStyle.onNormal.textColor = Color.white;
        _featureStyle.hover.textColor = _featureStyle.onHover.textColor = new Color(0.7f, 0.85f, 1f);
        _optionStyle = new GUIStyle(GUI.skin.toggle) { fontSize = 19 };
        _optionStyle.normal.textColor = _optionStyle.onNormal.textColor = new Color(0.9f, 0.9f, 0.9f);
        _optionStyle.hover.textColor = _optionStyle.onHover.textColor = new Color(0.7f, 0.85f, 1f);
        _descStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, wordWrap = true, normal = { textColor = new Color(0.65f, 0.7f, 0.78f) } };
        _buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 20, fontStyle = FontStyle.Bold };
        _buttonStyle.normal.background = _buttonBg;
        _buttonStyle.hover.background = _buttonHoverBg;
        _buttonStyle.active.background = _buttonHoverBg;
        _buttonStyle.normal.textColor = _buttonStyle.hover.textColor = _buttonStyle.active.textColor = Color.white;

        _optionLabelStyle = new GUIStyle(GUI.skin.label) { fontSize = 19, normal = { textColor = new Color(0.9f, 0.9f, 0.9f) } };
        _sliderBg = MakeTex(new Color(0.2f, 0.24f, 0.32f, 1f));
        _thumbBg = MakeTex(new Color(0.45f, 0.65f, 1f, 1f));
        _sliderStyle = new GUIStyle(GUI.skin.horizontalSlider) { fixedHeight = 8f, margin = new RectOffset(4, 4, 10, 4) };
        _sliderStyle.normal.background = _sliderBg;
        _sliderThumbStyle = new GUIStyle(GUI.skin.horizontalSliderThumb) { fixedWidth = 18f, fixedHeight = 22f };
        _sliderThumbStyle.normal.background = _sliderThumbStyle.hover.background =
            _sliderThumbStyle.active.background = _sliderThumbStyle.focused.background = _thumbBg;

        _sectionStyle = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, 0.78f, 0.35f) } };

        _fieldBg = MakeTex(new Color(0.12f, 0.15f, 0.22f, 1f));
        _textFieldStyle = new GUIStyle(GUI.skin.textField) { fontSize = 19, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(8, 8, 4, 4) };
        _textFieldStyle.normal.background = _textFieldStyle.hover.background =
            _textFieldStyle.focused.background = _textFieldStyle.active.background = _fieldBg;
        _textFieldStyle.normal.textColor = _textFieldStyle.hover.textColor =
            _textFieldStyle.focused.textColor = _textFieldStyle.active.textColor = Color.white;
    }

    private static Texture2D MakeTex(Color c)
    {
        var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }
}
