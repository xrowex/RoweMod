using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace rowemod.Mods
{
    internal partial class TrickMods
    {
        internal static bool CalibrationOpen { get; private set; }
        private static int calibrationSet;
        private static Texture2D directionWheel;
        private static Color[] wheelPixels;
        private static int wheelSignature;
        private static int highlightedSlot;
        private static Color[] basePixels;
        private static byte[] sectors;
        private static string[] setLabels = Array.Empty<string>();
        private static string[] setKeys = Array.Empty<string>();
        private static Vector2 pointerStick;
        private static bool draggingStick;
        private static readonly string[] compass = { "U", "UR", "R", "DR", "D", "DL", "L", "UL" };
        private const int WheelSize = 224;

        internal static void SetCalibration(bool open)
        {
            CalibrationOpen = open;
            pointerStick = Vector2.zero;
            draggingStick = false;
            if (open)
            {
                calibrationSet = Math.Max(0, FindSetIndex(_selectedTrickSet));
                CacheSetLabels();
            }
            Menu.scrollOffset = 0;
            Menu.ResetControllerNavigation();
            resetCalibrationFocus = true;
        }

        private static bool resetCalibrationFocus;

        private static void CacheSetLabels()
        {
            int count = rTrickSetData?.Length ?? 0;
            setLabels = new string[count];
            setKeys = new string[count];
            for (int i = 0; i < count; i++)
            {
                string key = rTrickSetData[i] == null ? "" : rTrickSetData[i].name;
                setKeys[i] = key;
                setLabels[i] = string.IsNullOrEmpty(key) ? "—" : TrickPresetCompatibility.SetIdentity(key);
            }
            calibrationSet = Mathf.Clamp(calibrationSet, 0, Math.Max(0, count - 1));
        }

        private static string HeldSet(Gamepad pad)
        {
            if (pad == null) return null;
            bool lb = pad.leftShoulder.isPressed, rb = pad.rightShoulder.isPressed;
            bool lt = pad.leftTrigger.isPressed, rt = pad.rightTrigger.isPressed;
            if (lb && rt) return "LB+RT";
            if (rb && lt) return "RB+LT";
            if (lb && rb) return "LB+RB";
            if (lt && rt) return "LT+RT";
            if (lb) return "LB";
            if (rb) return "RB";
            if (lt) return "LT";
            if (rt) return "RT";
            return null;
        }

        private static string MappedTrick(int slot)
        {
            if (slot < 0) return "Neutral";
            if (setLabels.Length == 0) return "No trick set";
            var set = rTrickSetData[calibrationSet];
            if (set == null) return "Unavailable";
            var obj = GetSlotReference(set, slot);
            if (!IsBmxTrickObject(obj)) return "Unassigned";
            string name = CleanTrickName(obj);
            return _trickEnabled.TryGetValue(set.name, out var flags) && slot < flags.Length && !flags[slot]
                ? name + "  (disabled)" : name;
        }

        private static void DrawCalibration()
        {
            if (resetCalibrationFocus)
            {
                GUI.FocusControl(null);
                resetCalibrationFocus = false;
            }

            var config = Config.trickCalibration;
            float scale = Menu.EffectiveUiScale;
            var pad = Gamepad.current;
            if (setLabels.Length != (rTrickSetData?.Length ?? 0) ||
                (setLabels.Length > 0 && rTrickSetData[calibrationSet] != null &&
                 rTrickSetData[calibrationSet].name != setKeys[calibrationSet]))
                CacheSetLabels();

            string held = HeldSet(pad);
            int heldIndex = held == null ? -1 : Array.IndexOf(setLabels, held);
            if (heldIndex >= 0) calibrationSet = heldIndex;

            Menu.BeginToolbar();
            if (Menu.ControllerButton("calibration_back", "Back to mapping", Menu.UiButtonStyle,
                    GUILayout.Width(154f * scale), GUILayout.Height(34f * scale)))
                SetCalibration(false);
            GUILayout.Space(10f * scale);
            GUILayout.Label("Controller Calibration Studio", Menu.UiHeaderStyle);
            GUILayout.FlexibleSpace();
            GUILayout.Label(config.enabled && TrickCalibrationRuntime.Bound ? "Active" : "Preview", Menu.UiBadgeStyle);
            Menu.EndToolbar();

            bool stack = Menu.ActiveContentWidth < 765f * scale;
            if (!stack) GUILayout.BeginHorizontal();
            Menu.BeginPane("Trick stick", null, stack ? GUILayout.ExpandWidth(true) :
                GUILayout.Width(Mathf.Round(Menu.ActiveContentWidth * .39f)));
            DrawStickPreview(config.Current, pad, scale);
            Menu.EndPane();
            if (!stack) GUILayout.Space(10f * scale);
            Menu.BeginAltPane("Profile", null, GUILayout.ExpandWidth(true));
            DrawProfileControls(config, scale);
            Menu.EndPane();
            if (!stack) GUILayout.EndHorizontal();
        }

        private static void DrawProfileControls(TrickCalibration config, float scale)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < config.profiles.Length; i++)
            {
                string label = config.profiles[i].name;
                if (string.IsNullOrWhiteSpace(label)) label = $"Profile {i + 1}";
                if (label.Length > 12) label = label.Substring(0, 11) + "…";
                if (Menu.ControllerButton($"cal_profile_{i}", label,
                        i == config.selected ? Menu.UiPillActiveStyle : Menu.UiPillStyle,
                        GUILayout.Height(34f * scale), GUILayout.ExpandWidth(true)))
                {
                    config.selected = i;
                    GUI.FocusControl(null);
                    Config.RequestSave();
                }
            }
            GUILayout.EndHorizontal();
            var profile = config.Current;
            var before = (profile.horizontal, profile.vertical, profile.deadX, profile.deadY,
                profile.gainX, profile.gainY, profile.name, config.enabled);
            GUILayout.Space(6f * scale);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Name", Menu.UiMutedStyle, GUILayout.Width(60f * scale));
            GUI.SetNextControlName("calibration_name");
            profile.name = GUILayout.TextField(profile.name, 22, Menu.UiSearchFieldStyle,
                GUILayout.ExpandWidth(true), GUILayout.Height(32f * scale));
            if (Menu.ControllerButton("cal_reset", "Reset profile", Menu.UiButtonStyle,
                    GUILayout.Width(124f * scale), GUILayout.Height(32f * scale)))
            {
                config.profiles[config.selected] = profile = new StickProfile { name = profile.name };
                GUI.FocusControl(null);
                Config.RequestSave();
            }
            GUILayout.EndHorizontal();
            Menu.ModernToggle("Use calibration in gameplay", ref config.enabled, "trick_calibration_enabled");
            GUILayout.Label(!TrickCalibrationRuntime.Available ? "Preview only. This game build has no verified calibration hooks." :
                !TrickCalibrationRuntime.Bound ? "Preview only until the local rider is ready." :
                config.enabled ? "Active profile saves on menu close. Steering and camera stay unchanged." :
                "Preview your settings here. Enable to use them on your next trick.", Menu.UiMutedWrappedStyle);

            GUILayout.Space(12f * scale);
            GUILayout.Label("Direction zones", Menu.UiHeaderStyle);
            GUILayout.BeginHorizontal();
            if (Menu.SecondaryButton("Balanced")) profile.horizontal = profile.vertical = 45;
            if (Menu.SecondaryButton("Wider sides")) { profile.horizontal = 65; profile.vertical = 45; }
            if (Menu.SecondaryButton("Wider diagonals")) profile.horizontal = profile.vertical = 30;
            GUILayout.EndHorizontal();
            Menu.ModernSlider("Left / right (°)", ref profile.horizontal, 10, 75, "cal_side");
            Menu.ModernSlider("Up / down (°)", ref profile.vertical, 10, 75, "cal_vertical");
            GUILayout.Label($"Each diagonal gets {profile.Diagonal:0.#}° of the remaining space.", Menu.UiMutedStyle);
            GUILayout.Space(14f * scale);
            GUILayout.Label("Stick response", Menu.UiHeaderStyle);
            Menu.ModernSlider("X deadzone (%)", ref profile.deadX, 1, 99, "cal_dx");
            Menu.ModernSlider("Y deadzone (%)", ref profile.deadY, 1, 99, "cal_dy");
            Menu.ModernSlider("X sensitivity (%)", ref profile.gainX, 50, 180, "cal_gx");
            Menu.ModernSlider("Y sensitivity (%)", ref profile.gainY, 50, 180, "cal_gy");
            profile.Normalize();
            if (before != (profile.horizontal, profile.vertical, profile.deadX, profile.deadY,
                    profile.gainX, profile.gainY, profile.name, config.enabled))
                Config.MarkDirty();
            GUILayout.Label($"Triggers at {profile.ThresholdX:P0} on X and {profile.ThresholdY:P0} on Y.", Menu.UiMutedStyle);
        }

        private static void DrawStickPreview(StickProfile profile, Gamepad pad, float scale)
        {
            GUILayout.Label(pad == null ? "No controller detected. Drag inside the wheel to test." :
                "Move the right stick or drag. Hold bumpers or triggers to test a set.", Menu.UiMutedWrappedStyle);
            float size = 276f * scale;
            Rect area = GUILayoutUtility.GetRect(0f, size, GUILayout.ExpandWidth(true), GUILayout.Height(size));
            Rect wheel = new Rect(area.center.x - size * .5f, area.y, size, size);
            Vector2 stick = pad == null ? Vector2.zero : pad.rightStick.ReadValue();
            Event e = Event.current;
            int id = GUIUtility.GetControlID("cal_preview".GetHashCode(), FocusType.Passive, wheel);
            if (e.type == EventType.MouseDown && e.button == 0 && wheel.Contains(e.mousePosition))
            {
                GUIUtility.hotControl = id;
                draggingStick = true;
                e.Use();
            }
            if (draggingStick && GUIUtility.hotControl == id)
            {
                Vector2 offset = (e.mousePosition - wheel.center) * (2f / size);
                pointerStick = Vector2.ClampMagnitude(new Vector2(offset.x, -offset.y), 1f);
                if (e.type == EventType.MouseUp)
                {
                    GUIUtility.hotControl = 0;
                    draggingStick = false;
                    e.Use();
                }
            }
            if (!draggingStick && stick.sqrMagnitude > .0144f) pointerStick = Vector2.zero;
            if (draggingStick || pointerStick.sqrMagnitude > 0) stick = pointerStick;
            int slot = profile.Resolve(stick.x, stick.y);
            if (e.type == EventType.Repaint)
            {
                DrawWheel(wheel, profile, slot);
                float radius = 7f * scale;
                var marker = wheel.center + new Vector2(stick.x, -stick.y) * (size * .5f);
                Menu.DrawStickMarker(new Rect(marker.x - radius, marker.y - radius, radius * 2, radius * 2));
            }
            GUILayout.Space(6f * scale);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"X {stick.x:0.00}    Y {stick.y:0.00}", Menu.UiMutedStyle);
            GUILayout.FlexibleSpace();
            if (Menu.ControllerButton("cal_center", "Center", Menu.UiMiniButtonStyle, GUILayout.Width(78f * scale)))
                pointerStick = Vector2.zero;
            GUILayout.EndHorizontal();
            GUILayout.Space(10f * scale);
            GUILayout.Label("Trick set", Menu.UiHeaderStyle);
            int columns = 4;
            for (int i = 0; i < setLabels.Length; i++)
            {
                if (i % columns == 0) GUILayout.BeginHorizontal();
                if (Menu.ControllerButton("cal_set_" + i, setLabels[i],
                        i == calibrationSet ? Menu.UiPillActiveStyle : Menu.UiPillStyle,
                        GUILayout.Height(33f * scale), GUILayout.ExpandWidth(true)))
                    calibrationSet = i;
                if (i % columns == columns - 1 || i == setLabels.Length - 1) GUILayout.EndHorizontal();
            }
            GUILayout.Space(10f * scale);
            string direction = slot < 0 ? "Inside deadzone" : FormatDirectionLabel(DefaultDirectionLabels[slot]);
            GUILayout.Label(direction, Menu.UiMutedStyle);
            GUILayout.Label(MappedTrick(slot), Menu.UiHeaderStyle);
        }

        // The wheel is cached until the profile, theme or selected sector changes.
        // Geometry uses the same classifier as the live rider, including axis gain.
        private static void DrawWheel(Rect area, StickProfile p, int selected)
        {
            int signature = HashCode.Combine(p.horizontal, p.vertical, p.deadX, p.deadY,
                p.gainX, p.gainY, Menu.styleRevision);
            if (directionWheel == null || wheelSignature != signature)
            {
                if (directionWheel == null)
                {
                    directionWheel = new Texture2D(WheelSize, WheelSize, TextureFormat.RGBA32, false)
                    {
                        hideFlags = HideFlags.HideAndDontSave,
                        wrapMode = TextureWrapMode.Clamp
                    };
                    wheelPixels = new Color[WheelSize * WheelSize];
                    basePixels = new Color[wheelPixels.Length];
                    sectors = new byte[wheelPixels.Length];
                }
                var accent = Menu.Accent;
                var side = new Color(.23f, .27f, .33f);
                var diagonal = new Color(.15f, .18f, .22f);
                var center = new Color(.075f, .089f, .105f);
                var innerSide = new Color(.13f, .154f, .19f);
                for (int y = 0; y < WheelSize; y++)
                {
                    float dy = (2f * y + 1) / WheelSize - 1;
                    for (int x = 0; x < WheelSize; x++)
                    {
                        float dx = (2f * x + 1) / WheelSize - 1;
                        float r2 = dx * dx + dy * dy;
                        int index = y * WheelSize + x;
                        if (r2 > 1f) continue;
                        int slot = p.Direction(dx, dy);
                        bool even = (slot & 1) == 0;
                        bool neutral = p.Neutral(dx, dy);
                        sectors[index] = r2 > .98f ? byte.MaxValue : (byte)slot;
                        basePixels[index] = r2 > .98f ? accent :
                            neutral ? (even ? innerSide : center) : even ? side : diagonal;
                    }
                }
                wheelSignature = signature;
                highlightedSlot = -2;
            }
            if (highlightedSlot != selected)
            {
                var highlight = Color.Lerp(new Color(.23f, .27f, .33f), Menu.Accent, .75f);
                for (int i = 0; i < wheelPixels.Length; i++)
                    wheelPixels[i] = sectors[i] == selected && basePixels[i].a > 0 ? highlight : basePixels[i];
                directionWheel.SetPixels(wheelPixels);
                directionWheel.Apply(false);
                highlightedSlot = selected;
            }
            GUI.DrawTexture(area, directionWheel);
            float diagonalAngle = (45f + (p.horizontal - p.vertical) * .25f) * Mathf.Deg2Rad;
            Vector2 diag = new Vector2(Mathf.Cos(diagonalAngle) / p.gainX, Mathf.Sin(diagonalAngle) / p.gainY).normalized;
            for (int i = 0; i < 8; i++)
            {
                Vector2 v = i switch
                {
                    0 => Vector2.up, 1 => diag, 2 => Vector2.right, 3 => new Vector2(diag.x, -diag.y),
                    4 => Vector2.down, 5 => -diag, 6 => Vector2.left, _ => new Vector2(-diag.x, diag.y)
                };
                Vector2 point = area.center + new Vector2(v.x, -v.y) * (area.width * .386f);
                float w = area.width * .14f;
                GUI.Label(new Rect(point.x - w * .5f, point.y - w * .33f, w, w * .66f),
                    compass[i], i == selected ? Menu.UiPillActiveStyle : Menu.UiBadgeStyle);
            }
        }
    }
}
