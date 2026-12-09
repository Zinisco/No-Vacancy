using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

[System.Serializable]
public class IntroTextEntry
{
    [TextArea] public string text;
    public float startTime;
    public float endTime;
}

public class IntroTextSequenceUI : MonoBehaviour
{
    public static IntroTextSequenceUI Instance { get; private set; }

    [SerializeField] private GameObject textRoot;
    [SerializeField] private CanvasGroup textCanvasGroup;
    [SerializeField] private TMP_Text textField;
    [SerializeField] private float fadeDuration = 1.25f;
    [SerializeField] private List<IntroTextEntry> entries = new();

    public bool IsPlaying { get; private set; }

    private void Awake()
    {
        Instance = this;
        Hide();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    // The authored timeline runs independently of the optional audio clip.
    public IEnumerator Play()
    {
        if (entries == null || entries.Count == 0)
            yield break;

        IsPlaying = true;
        if (textRoot != null)
            textRoot.SetActive(true);

        float started = Time.unscaledTime;
        foreach (var entry in entries)
        {
            if (entry == null || !float.IsFinite(entry.startTime) ||
                !float.IsFinite(entry.endTime) || entry.endTime <= entry.startTime)
                continue;

            while (Time.unscaledTime - started < entry.startTime)
                yield return null;

            if (textField != null)
                textField.text = entry.text;

            while (Time.unscaledTime - started < entry.endTime)
            {
                float elapsed = Time.unscaledTime - started;
                if (textCanvasGroup != null)
                    textCanvasGroup.alpha = fadeDuration > 0f ? Mathf.Clamp01(Mathf.Min(
                        elapsed - entry.startTime, entry.endTime - elapsed) / fadeDuration) : 1f;
                yield return null;
            }
        }

        Hide();
    }

    public void Hide()
    {
        IsPlaying = false;
        if (textRoot != null)
            textRoot.SetActive(false);
        if (textCanvasGroup != null)
            textCanvasGroup.alpha = 0f;
    }
}

