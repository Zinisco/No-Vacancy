using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class GameUIController : MonoBehaviour
{
    [SerializeField] private TMP_Text debugText;
    [SerializeField] private Button submitButton;
    internal RectTransform TutorialSubmit => submitButton != null ? (RectTransform)submitButton.transform : null;

    [SerializeField] private GameObject levelCompletePanel;
    [SerializeField] private List<StarRatingUI> stars = new();
    [SerializeField] private TMP_Text ratingText;

    private TMP_Text waitingLabel;

    internal void ShowWaitingCount(int count)
    {
        if (submitButton == null)
            return;
        if (waitingLabel == null && count > 0)
        {
            var label = new GameObject("Waiting to check in", typeof(RectTransform), typeof(TextMeshProUGUI));
            waitingLabel = label.GetComponent<TextMeshProUGUI>();
            var rect = waitingLabel.rectTransform;
            rect.SetParent(submitButton.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(270f, 36f);
            rect.anchoredPosition = new Vector2(0, 28f);
            waitingLabel.fontSize = 22;
            waitingLabel.alignment = TextAlignmentOptions.Center;
            waitingLabel.raycastTarget = false;
        }
        if (waitingLabel != null)
        {
            waitingLabel.gameObject.SetActive(count > 0);
            waitingLabel.text = $"{count} waiting to check in";
        }
    }

    public void SetDebugMessage(string message)
    {
        Debug.Log(message);

        if (debugText != null)
            debugText.text = message;
    }

    public void ShowGuestTooltip(GuestCard card)
    {
        if (TraitTooltipPanel.Instance != null && card != null)
            TraitTooltipPanel.Instance.ShowGuest(card);
    }

    public void ShowRoomTooltip(RoomSlot room)
    {
        if (TraitTooltipPanel.Instance != null && room != null)
            TraitTooltipPanel.Instance.ShowRoom(room);
    }

    public void HideTooltip()
    {
        if (TraitTooltipPanel.Instance != null)
            TraitTooltipPanel.Instance.Hide();
    }

    public void SetSubmitButtonState(bool canSubmit)
    {
        if (submitButton != null)
            submitButton.interactable = canSubmit;
    }

    private RectTransform resultsShield;
    private Button keepArranging;
    private Coroutine starAnimation;

    private void PrepareResults(UnityEngine.Events.UnityAction resume)
    {
        var panel = levelCompletePanel.transform;
        resultsShield = DirectoryUI.Box(panel.parent, "Results shield", 0, 0, 0, 0,
            new Color(0, 0, 0, .18f), true);
        resultsShield.anchorMin = Vector2.zero;
        resultsShield.anchorMax = Vector2.one;
        resultsShield.SetSiblingIndex(panel.GetSiblingIndex());

        keepArranging = DirectoryUI.Action(panel, "KeepArranging", "Keep Arranging", 0, -193, 512, 68,
            DirectoryUI.Paper, DirectoryUI.Ink, resume);
    }

    public void ShowLevelCompletePanel(int starsEarned, int satisfiedGuests, int totalGuests,
        UnityEngine.Events.UnityAction resume)
    {
        HideTooltip();
        if (levelCompletePanel != null)
        {
            if (resultsShield == null)
                PrepareResults(resume);
            resultsShield.gameObject.SetActive(true);
            levelCompletePanel.SetActive(true);
            keepArranging.gameObject.SetActive(starsEarned < 5);
            foreach (var button in levelCompletePanel.GetComponentsInChildren<Button>(true))
            {
                if (button == keepArranging)
                    continue;
                var rect = (RectTransform)button.transform;
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, starsEarned < 5 ? -296 : -264);
            }
        }

        if (ratingText != null)
            ratingText.text = $"Satisfied Guests: {satisfiedGuests} / {totalGuests}";

        var progress = LevelProgressManager.Instance;
        if (progress != null && levelCompletePanel != null &&
            (progress.Session == CampaignSession.Replay ||
             (progress.Session == CampaignSession.Campaign && progress.ConfiguredContentCompleted)))
        {
            foreach (var button in levelCompletePanel.GetComponentsInChildren<Button>(true))
            {
                if (button.name != "ContinueButton")
                    continue;
                var label = button.GetComponentInChildren<TMP_Text>(true);
                label.text = progress.Session == CampaignSession.Replay ? "Hotel Directory" : "Continue";
                label.fontSize = 23;
                ((RectTransform)button.transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 230);
            }
            if (progress.Session == CampaignSession.Replay)
            {
                var best = progress.BestStars(progress.ActiveChapterIndex, progress.ActiveLevelNumber);
                foreach (var text in levelCompletePanel.GetComponentsInChildren<TMP_Text>(true))
                    if (text.name == "LevelCompleteTitleText (TMP)")
                    {
                        text.rectTransform.sizeDelta = new Vector2(550, 90);
                        text.fontSize = 43;
                        text.text = $"Replay   /   Best {best} of 5";
                    }
            }
        }

        starAnimation = StartCoroutine(AnimateStarsRoutine(starsEarned));
    }

    public void HideLevelCompletePanel()
    {
        if (starAnimation != null)
        {
            StopCoroutine(starAnimation);
            starAnimation = null;
        }
        if (resultsShield != null)
            resultsShield.gameObject.SetActive(false);
        if (levelCompletePanel != null)
            levelCompletePanel.SetActive(false);

        for (int i = 0; i < stars.Count; i++)
        {
            if (stars[i] != null)
                stars[i].SetFilled(false);
        }
    }

    private IEnumerator AnimateStarsRoutine(int starsEarned)
    {
        starsEarned = Mathf.Clamp(starsEarned, 0, stars.Count);

        for (int i = 0; i < stars.Count; i++)
        {
            if (stars[i] != null)
                stars[i].SetFilled(false);
        }

        yield return new WaitForSeconds(0.3f);

        for (int i = 0; i < starsEarned; i++)
        {
            if (stars[i] != null)
                stars[i].SetFilled(true);

            yield return new WaitForSeconds(0.3f);
        }
    }
}
