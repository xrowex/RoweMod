using System;
using Il2CppTMPro;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace rowemod.Mods
{
    internal static class MainMenuLauncher
    {
        private static Canvas canvas;
        private static readonly Image[] accents = new Image[2];
        private static readonly TextMeshProUGUI[] labels = new TextMeshProUGUI[2];
        private static float nextFontLookup;

        internal static void Destroy()
        {
            if (canvas != null) UnityEngine.Object.Destroy(canvas.gameObject);
            canvas = null;
        }

        internal static void SetVisible(bool visible)
        {
            if (!visible)
            {
                if (canvas != null && canvas.gameObject.activeSelf) canvas.gameObject.SetActive(false);
                return;
            }
            if (canvas == null)
            {
                canvas = new GameObject("RoweMod Menu Launcher").AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = short.MaxValue;
                canvas.gameObject.AddComponent<GraphicRaycaster>();
                AddButton(0, "Open RoweMod", Main.OpenRoweModMenu);
                AddButton(1, "Animation Studio", RuntimeAnimationStudio.Open);
                nextFontLookup = 0;
            }
            if (!canvas.gameObject.activeSelf) canvas.gameObject.SetActive(true);
            canvas.scaleFactor = Menu.EffectiveUiScale;
            var accent = new Color(Config.misc.menuAccentR, Config.misc.menuAccentG, Config.misc.menuAccentB);
            // The native profile/settings header scales with the screen, independently of RoweMod's UI scale.
            float headerBottom = Screen.height * .10f / canvas.scaleFactor + 6f;
            for (int i = 0; i < accents.Length; i++)
            {
                if (accents[i].color != accent) accents[i].color = accent;
                var rect = labels[i].transform.parent.Cast<RectTransform>();
                var position = new Vector2(-36, -headerBottom - i * 40);
                if (rect.anchoredPosition != position) rect.anchoredPosition = position;
            }

            // The native menu may finish loading after the launcher's first frame.
            if (Time.unscaledTime >= nextFontLookup)
            {
                nextFontLookup = Time.unscaledTime + 1f;
                TMP_FontAsset menuFont = null;
                foreach (var label in UnityEngine.Object.FindObjectsOfType<TextMeshProUGUI>(true))
                {
                    if (label.gameObject.scene.name != "MainMenu" || label.font == null) continue;
                    if (string.Equals(label.text, "Play", StringComparison.OrdinalIgnoreCase))
                    {
                        menuFont = label.font;
                        break;
                    }
                    // The same shipped font also identifies the label when Play is localized.
                    if (label.font.name == "NotoSans-Regular SDF-ExtentededAscii") menuFont = label.font;
                }
                if (menuFont != null)
                {
                    foreach (var caption in labels) caption.font = menuFont;
                    nextFontLookup = float.PositiveInfinity;
                }
            }
            // Some game menu states temporarily disable their EventSystem.
            var events = EventSystem.current;
            var mouse = Mouse.current;
            if ((events == null || events.currentInputModule == null || !events.currentInputModule.isActiveAndEnabled) &&
                mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                var point = mouse.position.ReadValue();
                for (int i = 0; i < labels.Length; i++)
                    if (RectTransformUtility.RectangleContainsScreenPoint(labels[i].transform.parent.Cast<RectTransform>(), point))
                    {
                        if (i == 0) Main.OpenRoweModMenu(); else RuntimeAnimationStudio.Open();
                        break;
                    }
            }
        }

        private static void AddButton(int index, string caption, Action open)
        {
            var row = new GameObject(caption);
            row.transform.SetParent(canvas.transform, false);
            var panel = row.AddComponent<Image>();
            var rect = panel.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            rect.sizeDelta = new Vector2(176, 36);
            var button = row.AddComponent<Button>();
            button.targetGraphic = panel;
            var colors = button.colors;
            colors.normalColor = new Color(.10f, .12f, .15f, .98f);
            colors.highlightedColor = colors.selectedColor = new Color(.20f, .24f, .28f);
            colors.pressedColor = new Color(.14f, .18f, .23f);
            colors.fadeDuration = .08f;
            button.colors = colors;
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            button.onClick.AddListener(DelegateSupport.ConvertDelegate<UnityAction>(open));

            var edge = new GameObject("Accent");
            edge.transform.SetParent(row.transform, false);
            var stripe = accents[index] = edge.AddComponent<Image>();
            stripe.raycastTarget = false;
            stripe.rectTransform.anchorMin = Vector2.zero;
            stripe.rectTransform.anchorMax = Vector2.up;
            stripe.rectTransform.offsetMin = new Vector2(0, 5);
            stripe.rectTransform.offsetMax = new Vector2(2, -5);

            var text = new GameObject("Label");
            text.transform.SetParent(row.transform, false);
            var label = labels[index] = text.AddComponent<TextMeshProUGUI>();
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = new Vector2(14, 0);
            label.rectTransform.offsetMax = new Vector2(-8, 0);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.fontSize = 15f;
            label.color = Color.white;
            label.raycastTarget = false;
            label.text = caption;
        }
    }
}
