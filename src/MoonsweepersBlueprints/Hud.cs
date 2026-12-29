using System.Collections.Generic;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MoonsweepersBlueprints
{
    // On-screen help drawn with uGUI and TextMeshPro. IMGUI cannot be used: parts of it are stripped from the game build.
    internal class Hud
    {
        private const float FontSize = 20f;
        private const float MaxWidthShare = 0.4f;
        private const float Padding = 10f;

        private readonly GameAccess game;
        private GameObject root;
        private RectTransform panel;
        private TextMeshProUGUI label;
        private string shownText;

        public Hud(GameAccess game)
        {
            this.game = game;
        }

        private bool broken;

        // A failing HUD must never stop the mod itself, so errors only switch the HUD off.
        public void Show(List<string> lines)
        {
            if (broken)
                return;
            try
            {
                ShowLines(lines);
            }
            catch (System.Exception error)
            {
                broken = true;
                Plugin.Logger.LogError("On-screen help disabled: " + error);
            }
        }

        private void ShowLines(List<string> lines)
        {
            if (lines.Count == 0)
            {
                if (root != null)
                    root.SetActive(false);
                return;
            }
            if (root == null && !Create())
                return;

            root.SetActive(true);
            var text = string.Join("\n", lines);
            if (text == shownText)
                return;
            shownText = text;
            label.text = text;
            var size = TextSize(text, lines);
            panel.sizeDelta = new Vector2(size.x + Padding * 2f, size.y + Padding * 2f);
        }

        // The panel is only as wide as the longest line, at most a share of the screen.
        private Vector2 TextSize(string text, List<string> lines)
        {
            Vector2 size;
            try
            {
                size = label.GetPreferredValues(text);
            }
            catch (System.Exception)
            {
                var longest = 0;
                foreach (var line in lines)
                    longest = Mathf.Max(longest, line.Length);
                size = new Vector2(longest * FontSize * 0.5f, lines.Count * FontSize * 1.3f);
            }
            var maxWidth = Screen.width * MaxWidthShare;
            if (size.x > maxWidth)
            {
                // Long lines wrap, so the height is measured again for the limited width.
                size.x = maxWidth;
                try
                {
                    size.y = label.GetPreferredValues(text, maxWidth, 0f).y;
                }
                catch (System.Exception)
                {
                    size.y *= 2f;
                }
            }
            size.x = Mathf.Ceil(size.x) + 2f;
            size.y = Mathf.Max(Mathf.Ceil(size.y), FontSize * 1.3f);
            return size;
        }

        private bool Create()
        {
            var font = FindFont();
            if (font == null)
                return false;

            root = new GameObject("BlueprintHud");
            Object.DontDestroyOnLoad(root);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;

            var panelObject = new GameObject("Panel");
            panelObject.transform.SetParent(root.transform, false);
            var background = panelObject.AddComponent<Image>();
            background.color = new Color(0f, 0f, 0f, 0.65f);
            background.raycastTarget = false;
            panel = panelObject.GetComponent<RectTransform>();
            // Left edge, vertically centred, away from the milestone panel at the top.
            panel.anchorMin = new Vector2(0f, 0.5f);
            panel.anchorMax = new Vector2(0f, 0.5f);
            panel.pivot = new Vector2(0f, 0.5f);
            panel.anchoredPosition = new Vector2(16f, 0f);

            var labelObject = new GameObject("Text");
            labelObject.transform.SetParent(panelObject.transform, false);
            label = labelObject.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.fontSize = FontSize;
            label.color = Color.white;
            label.raycastTarget = false;
            var labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(Padding, Padding);
            labelRect.offsetMax = new Vector2(-Padding, -Padding);
            return true;
        }

        // Borrow the font of an existing game text, the default TMP font may not be shipped.
        private TMP_FontAsset FindFont()
        {
            var builder = game.Builder;
            if (builder != null && builder.prompt != null && builder.prompt.font != null)
                return builder.prompt.font;
            foreach (var found in Object.FindObjectsByType(Il2CppType.Of<TMP_Text>(), FindObjectsInactive.Include))
            {
                var text = found.TryCast<TMP_Text>();
                if (text != null && text.font != null)
                    return text.font;
            }
            return null;
        }
    }
}
