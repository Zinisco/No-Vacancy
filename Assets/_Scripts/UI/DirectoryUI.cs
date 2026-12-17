using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

// Shared primitives in the MainMenu canvas's 1920-wide coordinate space.
internal static class DirectoryUI
{
    internal static readonly Color Ink = new Color32(32, 53, 76, 255);
    internal static readonly Color Paper = new Color32(249, 244, 229, 255);
    internal static readonly Color Brass = new Color32(255, 208, 119, 255);
    internal static readonly Color Teal = new Color32(32, 105, 102, 255);
    internal static readonly Color Slate = new Color32(74, 94, 115, 255);

    internal static RectTransform Box(Transform parent, string name, float x, float y, float w, float h,
        Color color, bool block = false)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x, y);
        if (color.a > 0)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = block;
        }
        return rect;
    }

    internal static TMP_Text Label(Transform parent, string name, string value, float x, float y,
        float w, float h, float size, Color color, bool bold = false, bool left = false)
    {
        var text = Box(parent, name, x, y, w, h, Color.clear).gameObject.AddComponent<TextMeshProUGUI>();
        text.raycastTarget = false;
        text.text = value;
        text.fontSize = size;
        text.color = color;
        text.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        text.alignment = left ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center;
        return text;
    }

    internal static Button Action(Transform parent, string name, string caption, float x, float y,
        float w, float h, Color background, Color foreground, UnityAction click)
    {
        var rect = Box(parent, name, x, y, w, h, background, true);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = rect.GetComponent<Image>();
        button.onClick.AddListener(click);
        if (caption != null)
            Label(rect, "Caption", caption, 0, 0, w - 12, h, 28, foreground, true);
        return button;
    }

    internal static void Star(Transform parent, float x, float y, float size, Color color)
    {
        var star = Box(parent, "Star", x, y, size, size, Color.clear).gameObject.AddComponent<DirectoryStar>();
        star.color = color;
        star.raycastTarget = false;
    }
}

[RequireComponent(typeof(CanvasRenderer))]
internal sealed class DirectoryStar : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        mesh.AddVert(Vector3.zero, color, Vector2.zero);
        for (int i = 0; i < 10; i++)
        {
            float angle = i * Mathf.PI / 5;
            float radius = rectTransform.rect.width * (i % 2 == 0 ? .5f : .23f);
            mesh.AddVert(new Vector3(Mathf.Sin(angle), Mathf.Cos(angle)) * radius, color, Vector2.zero);
        }
        for (int i = 1; i <= 10; i++)
            mesh.AddTriangle(0, i, i % 10 + 1);
    }
}
