using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class TooltipTraitRowUI : MonoBehaviour
{
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text labelText;

    private void Awake()
    {
        if (iconImage == null)
            iconImage = GetComponentInChildren<Image>(true);

        if (labelText == null)
            labelText = GetComponentInChildren<TMP_Text>(true);

        ((RectTransform)transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 36f);
        if (iconImage != null)
        {
            RectTransform icon = iconImage.rectTransform;
            icon.anchorMin = icon.anchorMax = new Vector2(0f, 0.5f);
            icon.pivot = new Vector2(0f, 0.5f);
            icon.anchoredPosition = Vector2.zero;
            icon.sizeDelta = Vector2.one * 28f;
            iconImage.preserveAspect = true;
        }
    }

    public void SetRowHeight(float height)
    {
        ((RectTransform)transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        if (iconImage != null)
            iconImage.rectTransform.sizeDelta = Vector2.one * Mathf.Min(28f, height - 2f);
    }

    public void SetData(Sprite icon, string label)
    {
        if (iconImage != null)
        {
            iconImage.sprite = icon;
            iconImage.enabled = icon != null;
        }

        if (labelText != null)
        {
            RectTransform rect = labelText.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(icon != null ? 36f : 0f, 0f);
            rect.offsetMax = Vector2.zero;
            labelText.margin = Vector4.zero;
            labelText.alignment = TextAlignmentOptions.Left;
            labelText.fontSize = 20;
            labelText.enableAutoSizing = true;
            labelText.fontSizeMin = 14;
            labelText.fontSizeMax = 20;
            labelText.text = label;
        }
    }
}
