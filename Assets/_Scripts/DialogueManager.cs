using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class DialogueManager : MonoBehaviour
{
    private enum PlaybackState { Idle, TitleCard, Typing, WaitingForVoice, Ready, Closing }

    public static DialogueManager Instance { get; private set; }
    public static bool BlocksGameInput => Instance != null &&
        (Instance.IsPlaying || Time.frameCount <= Instance.inputBlockedThroughFrame);

    [Header("Shared Root")]
    [SerializeField] private GameObject storyRoot;
    [SerializeField] private CanvasGroup storyCanvasGroup;

    [Header("Dialogue UI")]
    [SerializeField] private GameObject dialogueRoot;
    [SerializeField] private TMP_Text bodyText;

    [Header("Audio")]
    [SerializeField] private AudioSource voiceSource;

    [Header("Timing")]
    [SerializeField] private float fadeDuration = 0.25f;
    [SerializeField] private float typeSpeed = 0.025f;
    [SerializeField] private float delayAfterVoice = 0.35f;

    private PlaybackState state;
    private DialogueSequence currentSequence;
    private int lineIndex;
    private int inputBlockedThroughFrame = -1;
    private int lastAdvanceFrame = -1;
    private Canvas overlayCanvas;
    private RectTransform skipRect;
    private TMP_Text speaker;

    private void ShowSpeaker(string name)
    {
        if (bodyText == null || string.IsNullOrWhiteSpace(name))
        {
            if (speaker != null)
                speaker.gameObject.SetActive(false);
            return;
        }
        if (speaker == null)
        {
            speaker = DirectoryUI.Label(bodyText.transform, "Story speaker", "", 0, 10,
                bodyText.rectTransform.rect.width, 44, 32, new Color32(255, 220, 151, 255), true, true);
            speaker.font = bodyText.font;
            var rect = speaker.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            // Account for the negative text margins in the authored phone panel.
            rect.anchoredPosition = new Vector2(bodyText.margin.x, 54f - bodyText.margin.y);
        }
        speaker.text = name;
        speaker.gameObject.SetActive(true);
    }
    private AudioSource ambienceSource;
    private AudioSource titleAudioSource;
    private IntroTextSequenceUI titleCard;
    private Action onCompleted;
    private Coroutine lineRoutine;

    public bool IsPlaying => state != PlaybackState.Idle;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        HidePresentation();
    }

    private void Update()
    {
        if (!IsPlaying)
            return;

        var keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            Skip();
            return;
        }

        var mouse = Mouse.current;
        bool clicked = mouse != null && mouse.leftButton.wasPressedThisFrame &&
            (skipRect == null || !RectTransformUtility.RectangleContainsScreenPoint(
                skipRect, mouse.position.ReadValue(), overlayCanvas.worldCamera));
        if (clicked || (keyboard != null &&
            (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame)))
            Advance();
    }

    public bool Play(DialogueSequence sequence, Action completed = null,
        AudioSource ambience = null, AudioClip ambienceClip = null)
    {
        if (!isActiveAndEnabled || IsPlaying || TutorialController.BlocksPause || sequence == null || !sequence.HasPlayableLines)
            return false;

        Begin(completed);
        currentSequence = sequence;
        lineIndex = -1;
        if (dialogueRoot != null)
            dialogueRoot.SetActive(true);

        if (ambience != null && ambienceClip != null)
        {
            ambienceSource = ambience;
            ambienceSource.clip = ambienceClip;
            ambienceSource.loop = true;
            ambienceSource.Play();
        }

        ShowNextLine();
        return true;
    }

    public bool PlayTitleCard(IntroTextSequenceUI title, AudioSource source, AudioClip clip,
        float delay, Action completed)
    {
        if (!isActiveAndEnabled || IsPlaying || TutorialController.BlocksPause || title == null || !title.isActiveAndEnabled)
            return false;

        Begin(completed);
        state = PlaybackState.TitleCard;
        titleCard = title;
        titleAudioSource = source;
        StartCoroutine(RunTitleCard(clip, delay));
        return true;
    }

    private IEnumerator RunTitleCard(AudioClip clip, float delay)
    {
        if (delay > 0f)
            yield return new WaitForSecondsRealtime(delay);

        if (titleAudioSource != null && clip != null)
        {
            titleAudioSource.clip = clip;
            titleAudioSource.loop = false;
            titleAudioSource.Play();
        }

        yield return titleCard.Play();
        yield return Close();
    }

    private void Begin(Action completed)
    {
        onCompleted = completed;
        lastAdvanceFrame = Time.frameCount;
        EventSystem.current?.SetSelectedGameObject(null);
        if (storyRoot != null)
            storyRoot.SetActive(true);
        if (storyCanvasGroup != null)
            storyCanvasGroup.alpha = 1f;

        if (overlayCanvas == null)
            CreateSkipControl();
        if (overlayCanvas != null)
        {
            overlayCanvas.transform.SetAsLastSibling();
            overlayCanvas.gameObject.SetActive(true);
        }
    }

    private void ShowNextLine()
    {
        while (++lineIndex < currentSequence.lines.Count)
        {
            var line = currentSequence.lines[lineIndex];
            if (line == null || (string.IsNullOrWhiteSpace(line.text) && line.voiceClip == null))
                continue;

            if (voiceSource != null)
            {
                voiceSource.Stop();
                voiceSource.loop = false;
                if (line.voiceClip != null)
                {
                    voiceSource.clip = line.voiceClip;
                    voiceSource.Play();
                }
            }

            ShowSpeaker(line.speaker);
            state = PlaybackState.Typing;
            lineRoutine = StartCoroutine(TypeLine(line));
            return;
        }

        ShowSpeaker(null);
        state = PlaybackState.Closing;
        StartCoroutine(Close());
    }

    private IEnumerator TypeLine(DialogueLine line)
    {
        string value = line.text ?? "";
        if (bodyText != null)
        {
            bodyText.text = value;
            bodyText.maxVisibleCharacters = 0;
            bodyText.ForceMeshUpdate();
            int count = bodyText.textInfo.characterCount;
            for (int visible = 1; visible <= count && typeSpeed > 0f; visible++)
            {
                bodyText.maxVisibleCharacters = visible;
                yield return new WaitForSecondsRealtime(typeSpeed);
            }

            bodyText.maxVisibleCharacters = int.MaxValue;
        }

        if (voiceSource != null && line.voiceClip != null && voiceSource.isPlaying)
        {
            state = PlaybackState.WaitingForVoice;
            float deadline = Time.realtimeSinceStartup + line.voiceClip.length /
                Mathf.Max(0.01f, Mathf.Abs(voiceSource.pitch)) + 0.25f;
            while (voiceSource != null && voiceSource.isPlaying && Time.realtimeSinceStartup < deadline)
                yield return null;

            if (delayAfterVoice > 0f)
                yield return new WaitForSecondsRealtime(delayAfterVoice);
        }

        state = PlaybackState.Ready;
    }

    private void Advance()
    {
        if (lastAdvanceFrame == Time.frameCount)
            return;

        lastAdvanceFrame = Time.frameCount;
        if (state == PlaybackState.Typing)
        {
            if (lineRoutine != null)
                StopCoroutine(lineRoutine);
            if (bodyText != null)
                bodyText.maxVisibleCharacters = int.MaxValue;
            state = PlaybackState.Ready;
        }
        else if (state == PlaybackState.Ready)
        {
            ShowNextLine();
        }
    }

    private IEnumerator Close()
    {
        state = PlaybackState.Closing;
        voiceSource?.Stop();
        titleAudioSource?.Stop();
        ambienceSource?.Stop();
        if (dialogueRoot != null)
            dialogueRoot.SetActive(false);

        if (storyCanvasGroup != null && fadeDuration > 0f)
        {
            float alpha = storyCanvasGroup.alpha;
            float elapsed = 0f;
            while (elapsed < fadeDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                storyCanvasGroup.alpha = Mathf.Lerp(alpha, 0f, elapsed / fadeDuration);
                yield return null;
            }
        }

        Finish(true);
    }

    public void Skip()
    {
        if (IsPlaying)
            Finish(true);
    }

    public void Cancel()
    {
        if (IsPlaying)
            Finish(false);
    }

    private void Finish(bool completed)
    {
        StopAllCoroutines();
        voiceSource?.Stop();
        titleAudioSource?.Stop();
        ambienceSource?.Stop();
        titleCard?.Hide();
        titleCard = null;
        titleAudioSource = null;
        ambienceSource = null;
        lineRoutine = null;
        currentSequence = null;
        state = PlaybackState.Idle;
        inputBlockedThroughFrame = Time.frameCount + 1;
        HidePresentation();

        var callback = onCompleted;
        onCompleted = null;
        if (completed)
            callback?.Invoke();
    }

    private void HidePresentation()
    {
        ShowSpeaker(null);
        if (overlayCanvas != null)
            overlayCanvas.gameObject.SetActive(false);
        if (storyCanvasGroup != null)
            storyCanvasGroup.alpha = 0f;
        if (storyRoot != null)
            storyRoot.SetActive(false);
        if (dialogueRoot != null)
            dialogueRoot.SetActive(false);
    }

    private void OnDisable() => Cancel();

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
        if (overlayCanvas != null)
            Destroy(overlayCanvas.gameObject);
    }

    // The transparent image captures clicks that would otherwise reach the board.
    private void CreateSkipControl()
    {
        Canvas parent = GetComponentInParent<Canvas>();
        if (parent == null && storyRoot != null)
            parent = storyRoot.GetComponentInParent<Canvas>();
        if (parent == null)
            return;

        parent = parent.rootCanvas;
        var shield = new GameObject("Dialogue input overlay", typeof(RectTransform), typeof(Canvas),
            typeof(GraphicRaycaster), typeof(Image));
        shield.transform.SetParent(parent.transform, false);
        var shieldRect = (RectTransform)shield.transform;
        shieldRect.anchorMin = Vector2.zero;
        shieldRect.anchorMax = Vector2.one;
        shieldRect.offsetMin = shieldRect.offsetMax = Vector2.zero;
        shield.GetComponent<Image>().color = Color.clear;
        overlayCanvas = shield.GetComponent<Canvas>();
        overlayCanvas.overrideSorting = true;
        overlayCanvas.sortingLayerID = parent.sortingLayerID;
        overlayCanvas.sortingOrder = parent.sortingOrder + 1;

        var control = new GameObject("Skip dialogue", typeof(RectTransform), typeof(Image), typeof(Button));
        control.transform.SetParent(shield.transform, false);
        skipRect = (RectTransform)control.transform;
        skipRect.anchorMin = skipRect.anchorMax = new Vector2(1, 0);
        skipRect.pivot = new Vector2(1, 0);
        skipRect.anchoredPosition = new Vector2(-40f, 100f);
        skipRect.sizeDelta = new Vector2(112f, 46f);
        var button = control.GetComponent<Button>();
        button.targetGraphic = control.GetComponent<Image>();
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(Skip);

        var caption = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        caption.transform.SetParent(control.transform, false);
        var captionRect = (RectTransform)caption.transform;
        captionRect.anchorMin = Vector2.zero;
        captionRect.anchorMax = Vector2.one;
        captionRect.offsetMin = captionRect.offsetMax = Vector2.zero;
        var label = caption.GetComponent<TextMeshProUGUI>();
        if (bodyText != null)
            label.font = bodyText.font;
        label.text = "Skip";
        label.color = Color.black;
        label.fontSize = 26f;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
    }
}

