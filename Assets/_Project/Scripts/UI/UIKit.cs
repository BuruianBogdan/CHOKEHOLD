using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ChokeHold.UI
{
    /// <summary>Piese comune pentru ecranele construite din cod (meniu, scoreboard, kill feed, rezultate).</summary>
    public static class UIKit
    {
        public static readonly Color Panel = new Color(0.05f, 0.06f, 0.07f, 0.92f);
        public static readonly Color Row = new Color(1f, 1f, 1f, 0.04f);
        public static readonly Color Button = new Color(0.2f, 0.22f, 0.25f, 1f);
        public static readonly Color Accent = new Color(1f, 0.84f, 0.35f);
        public static readonly Color Muted = new Color(0.7f, 0.72f, 0.75f);
        // aceleasi culori ca scorul din HUD (RoundHUD)
        public static readonly Color Attackers = new Color(0.45f, 0.65f, 1f);
        public static readonly Color Defenders = new Color(1f, 0.45f, 0.4f);

        public static RectTransform Canvas(Transform parent, string name, int order, bool interactive)
        {
            GameObject canvasObject = new GameObject(name);
            canvasObject.transform.SetParent(parent, false);
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            if (interactive)
            {
                canvasObject.AddComponent<GraphicRaycaster>();
                EnsureEventSystem();
            }
            return canvasObject.GetComponent<RectTransform>();
        }

        public static void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindAnyObjectByType<EventSystem>() != null)
            {
                return;
            }
            GameObject go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<InputSystemUIInputModule>();
        }

        public static RectTransform Box(RectTransform parent, string name, Vector2 anchor, Vector2 position, Vector2 size, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Image image = go.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }

        public static TMP_Text Text(RectTransform parent, string name, Vector2 anchor, Vector2 position, Vector2 size,
            float fontSize, TextAlignmentOptions alignment, Color? color = null)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            TextMeshProUGUI text = go.AddComponent<TextMeshProUGUI>();
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.fontStyle = FontStyles.Bold;
            text.richText = true;
            text.raycastTarget = false;
            text.color = color ?? Color.white;
            text.text = string.Empty;
            return text;
        }

        public static TMP_Text MakeButton(RectTransform parent, string name, Vector2 anchor, Vector2 position, Vector2 size,
            string label, Action onClick)
        {
            RectTransform rect = Box(parent, name, anchor, position, size, Button);
            Image image = rect.GetComponent<Image>();
            image.raycastTarget = true;
            Button button = rect.gameObject.AddComponent<Button>();
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.4f, 1.4f, 1.4f);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f);
            button.colors = colors;
            button.targetGraphic = image;
            button.onClick.AddListener(() => onClick());

            TMP_Text text = Text(rect, "Label", new Vector2(0.5f, 0.5f), Vector2.zero, size, 28f, TextAlignmentOptions.Center);
            text.text = label;
            return text;
        }

        public static TMP_InputField Input(RectTransform parent, string name, Vector2 anchor, Vector2 position, Vector2 size,
            string value, string placeholder)
        {
            RectTransform rect = Box(parent, name, anchor, position, size, new Color(0f, 0f, 0f, 0.55f));
            rect.GetComponent<Image>().raycastTarget = true;

            RectTransform area = new GameObject("Text Area", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
            area.SetParent(rect, false);
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = new Vector2(16f, 6f);
            area.offsetMax = new Vector2(-16f, -6f);

            TMP_Text hint = Text(area, "Placeholder", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, 28f, TextAlignmentOptions.Left, Muted);
            Stretch(hint.rectTransform);
            hint.text = placeholder;
            hint.fontStyle = FontStyles.Italic;

            TMP_Text text = Text(area, "Text", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, 28f, TextAlignmentOptions.Left);
            Stretch(text.rectTransform);

            TMP_InputField field = rect.gameObject.AddComponent<TMP_InputField>();
            field.textViewport = area;
            field.textComponent = text;
            field.placeholder = hint;
            field.text = value;
            return field;
        }

        public static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        public static Color TeamColor(Gameplay.Team team) => team == Gameplay.Team.Attackers ? Attackers : Defenders;

        public static string Hex(Color color) => ColorUtility.ToHtmlStringRGB(color);
    }
}
