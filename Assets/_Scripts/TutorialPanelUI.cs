using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal sealed class TutorialPanelUI
{
    private readonly RectTransform root;
    private readonly RectTransform panel;
    private readonly TextMeshProUGUI speaker;
    private readonly TextMeshProUGUI body;
    private readonly TextMeshProUGUI waiting;
    private readonly TextMeshProUGUI hint;
    private readonly RectTransform viewport;
    private readonly ScrollRect scroll;
    private readonly Button next;
    private readonly List<RectTransform[]> outlines = new();
    private readonly Vector3[] corners = new Vector3[4];

    internal RectTransform WaitingLabel => waiting.rectTransform;

    private readonly bool nearReception;

    internal void SetDragging(bool dragging)
    {
        // Keep the board visible throughout the drag, including the card under the pointer.
        panel.gameObject.SetActive(!dragging);
    }

    internal TutorialPanelUI(Canvas parent, Action onNext, Action onSkip, bool nearReception)
    {
        this.nearReception = nearReception;
        root = Rect("Interactive Tutorial", parent.transform);
        Stretch(root);
        var canvas = root.gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingLayerID = parent.sortingLayerID;
        canvas.sortingOrder = parent.sortingOrder + 3;
        root.gameObject.AddComponent<GraphicRaycaster>();

        panel = Rect("Tutorial panel", root);
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f);
        panel.pivot = new Vector2(0.5f, 1f);
        panel.anchoredPosition = new Vector2(0f, -8f);
        panel.sizeDelta = new Vector2(1080f, 98f);
        if (nearReception)
        {
            // Single-floor hotels leave a clear band between the rooms and reception.
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.38f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
        }
        Paint(panel, new Color32(31, 46, 69, 250));

        speaker = Label("Speaker", panel, 22f, 18f, -4f, 180f, 27f);
        waiting = Label("Waiting guests", panel, 17f, 828f, -5f, 234f, 24f);
        waiting.alignment = TextAlignmentOptions.TopRight;
        hint = Label("Instruction", panel, 16f, 525f, -5f, 302f, 24f);
        hint.alignment = TextAlignmentOptions.TopRight;

        if (nearReception)
        {
            speaker.fontSize = 29;
            speaker.color = new Color32(255, 220, 151, 255);
            Place(speaker.rectTransform, 26, -10, 190, 38);
            Place(hint.rectTransform, 334, -11, 465, 34);
            hint.fontSize = 22;
        }
        viewport = Rect("Dialogue viewport", panel);
        Place(viewport, 18f, -30f, 796f, 61f);
        if (nearReception)
            Place(viewport, 26, -52, 784, 126);
        Paint(viewport, Color.clear, true);
        viewport.gameObject.AddComponent<RectMask2D>();
        scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 24f;
        body = Label("Dialogue", viewport, 20f, 0f, 0f, 790f, 61f);
        if (nearReception)
        {
            Place(body.rectTransform, 0, 0, 780, 126);
            body.fontSize = 26;
            body.lineSpacing = 3;
        }
        body.textWrappingMode = TextWrappingModes.Normal;
        scroll.viewport = viewport;
        scroll.content = body.rectTransform;

        next = Control("Next", 831f, onNext);
        Control("Skip", 951f, onSkip);
        Hide();
    }

    internal void Show(string name, string text)
    {
        speaker.text = name;
        body.text = text;
        float height = body.GetPreferredValues(text, body.rectTransform.rect.width, 0f).y;
        // Allow a third line inside the measured gap above the hotel. Longer previews still scroll.
        float extra = height > 61f ? 9f : 0f;
        panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, nearReception ? 190f : 98f + extra);
        viewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, nearReception ? 126f : 61f + extra);
        body.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(viewport.rect.height, height));
        body.rectTransform.anchoredPosition = Vector2.zero;
        scroll.vertical = height > viewport.rect.height;
        scroll.verticalNormalizedPosition = 1f;
        root.gameObject.SetActive(true);
    }

    internal void SetControls(bool canAdvance, string actionHint, int waitingGuests)
    {
        next.gameObject.SetActive(canAdvance);
        hint.text = scroll.vertical ? "Scroll to read more" : actionHint;
        waiting.text = waitingGuests > 0 ? $"{waitingGuests} waiting to check in" : "";
    }

    internal void SetHighlights(IReadOnlyList<RectTransform> targets)
    {
        int i = 0;
        foreach (var target in targets)
        {
            if (target == null || !target.gameObject.activeInHierarchy)
                continue;

            if (i == outlines.Count)
            {
                var lines = new RectTransform[4];
                for (int side = 0; side < 4; side++)
                {
                    lines[side] = Rect("Tutorial highlight", root);
                    lines[side].SetSiblingIndex(0);
                    Paint(lines[side], new Color32(255, 197, 78, 255));
                }
                outlines.Add(lines);
            }

            target.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var corner in corners)
            {
                Vector2 point = root.InverseTransformPoint(corner);
                min = Vector2.Min(point, min);
                max = Vector2.Max(point, max);
            }

            min -= Vector2.one * 3f;
            max += Vector2.one * 3f;
            Vector2 center = (min + max) * 0.5f;
            Vector2 size = max - min;
            var outline = outlines[i++];
            Line(outline[0], new Vector2(center.x, min.y), new Vector2(size.x + 3f, 3f));
            Line(outline[1], new Vector2(center.x, max.y), new Vector2(size.x + 3f, 3f));
            Line(outline[2], new Vector2(min.x, center.y), new Vector2(3f, size.y));
            Line(outline[3], new Vector2(max.x, center.y), new Vector2(3f, size.y));
        }

        for (; i < outlines.Count; i++)
            foreach (var line in outlines[i])
                line.gameObject.SetActive(false);
    }

    internal void Hide()
    {
        if (root == null)
            return;

        SetHighlights(Array.Empty<RectTransform>());
        root.gameObject.SetActive(false);
    }

    internal void Destroy()
    {
        Hide();
        if (root != null)
            UnityEngine.Object.Destroy(root.gameObject);
    }

    private Button Control(string name, float x, Action callback)
    {
        var rect = Rect(name, panel);
        Place(rect, x, nearReception ? -69f : -39f, 106f, nearReception ? 54f : 43f);
        var image = Paint(rect, new Color32(242, 237, 227, 255), true);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() => callback());
        var label = Label("Label", rect, nearReception ? 23f : 19f, 0f, 0f, 106f, nearReception ? 54f : 43f);
        label.color = new Color32(31, 46, 69, 255);
        label.alignment = TextAlignmentOptions.Center;
        label.text = name;
        return button;
    }

    private static TextMeshProUGUI Label(string name, Transform parent, float size, float x, float y, float w, float h)
    {
        var rect = Rect(name, parent);
        Place(rect, x, y, w, h);
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.fontSize = size;
        label.raycastTarget = false;
        return label;
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static Image Paint(RectTransform rect, Color color, bool raycasts = false)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycasts;
        return image;
    }

    private static void Line(RectTransform line, Vector2 position, Vector2 size)
    {
        line.anchoredPosition = position;
        line.sizeDelta = size;
        line.gameObject.SetActive(true);
    }

    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}
