using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

internal sealed class TutorialController : MonoBehaviour
{
    private static TutorialController instance;
    internal static bool BlocksPause => instance != null &&
        (instance.Active || Time.frameCount <= instance.blockThroughFrame);
    internal bool Active => current != null;
    internal bool CanPlay => !Active || Step.interaction == TutorialInteraction.Action;
    internal bool CanSubmit => !Active || Step.completion == TutorialCompletionCondition.Submitted;

    private GameManager board;
    private LevelProgressManager progress;
    private TutorialPanelUI panel;
    private AudioSource voice;
    private List<InteractiveTutorialEntry> pending;
    private InteractiveTutorialEntry current;
    private InteractiveTutorialStep Step => current.sequence.steps[stepIndex];
    private readonly List<RectTransform> targets = new();
    private readonly List<GuestEmoteUI> heldEmotes = new();
    private GuestCard lastPlaced;
    private GuestCard lastArrival;
    private int placementCount;
    private int placementAtStepStart;
    private int arrivalCount;
    private int consumedArrival;
    private int stepIndex;
    private int changedFrame = -1;
    private int blockThroughFrame = -1;
    private bool missingTarget;
    private bool submitted;

    internal void Initialize(GameManager game, LevelProgressManager campaign, List<InteractiveTutorialEntry> entries)
    {
        var canvas = game.TutorialSubmit?.GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            enabled = false;
            return;
        }
        instance = this;
        board = game;
        progress = campaign;
        pending = entries;
        panel = new TutorialPanelUI(canvas.rootCanvas, Next, Skip);
        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        Pump();
    }

    internal void RecordPlacement(GuestCard card)
    {
        lastPlaced = card;
        placementCount++;
    }

    internal void RecordArrival(GuestCard card)
    {
        lastArrival = card;
        arrivalCount++;
    }

    internal void RecordSubmission()
    {
        submitted = true;
        if (Active && Step.completion == TutorialCompletionCondition.Submitted &&
            stepIndex == current.sequence.steps.Count - 1)
            Finish(seen: true);
        else
            Finish(seen: false);
    }

    private void Update()
    {
        if (!Active || DialogueManager.BlocksGameInput)
            return;
        var keyboard = Keyboard.current;
        if (keyboard == null)
            return;
        if (keyboard.escapeKey.wasPressedThisFrame)
            Skip();
        else if (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame)
            Next();
    }

    private void LateUpdate()
    {
        if (panel == null || submitted || DialogueManager.BlocksGameInput)
            return;
        Pump();
        if (!Active)
            return;

        ResolveTargets(Step);
        missingTarget = !CanComplete() && (Step.requireTarget && targets.Count == 0 ||
            Step.completion == TutorialCompletionCondition.GuestArrived && board.TutorialWaitingCount == 0);
        UpdateEmoteHolds();
        panel.SetHighlights(targets);
        panel.SetControls(IsManual || missingTarget, IsManual || missingTarget ? "" : ActionHint(), board.TutorialWaitingCount);
        if (!IsManual && board.TutorialIdle && Time.frameCount > changedFrame && CanComplete())
        {
            if (Step.completion == TutorialCompletionCondition.GuestArrived)
                consumedArrival++;
            Advance();
        }
    }

    private bool IsManual => Step.completion == TutorialCompletionCondition.Next;

    private void Pump()
    {
        if (Active || submitted || !board.TutorialIdle || Time.frameCount <= blockThroughFrame)
            return;

        int selected = pending.FindIndex(entry =>
        {
            if (entry.startOnAdditionalArrival && arrivalCount == 0)
                return false;
            if (!entry.requireOpeningTarget && entry.condition == TutorialMechanic.Always)
                return true;
            var firstStep = entry.sequence.steps[0];
            if (firstStep.targets == null || firstStep.targets.Count == 0)
                return !entry.requireOpeningTarget;
            ResolveTargets(firstStep);
            return targets.Count > 0;
        });
        if (selected < 0)
            return;

        current = pending[selected];
        pending.RemoveAt(selected);
        stepIndex = 0;
        ShowStep();
    }

    private void ResolveTargets(InteractiveTutorialStep step)
    {
        targets.Clear();
        if (step.targets == null)
            return;

        foreach (var target in step.targets)
        {
            if (target == null)
                continue;
            var matches = TutorialTargetResolver.Resolve(board, panel, lastPlaced, lastArrival, target)
                .Where(rect => rect != null && (rect == panel.WaitingLabel || rect.gameObject.activeInHierarchy));
            foreach (var rect in target.all || target.part == TutorialTargetPart.RoomPreferences ? matches : matches.Take(1))
                if (!targets.Contains(rect))
                    targets.Add(rect);
        }
    }

    private void UpdateEmoteHolds()
    {
        for (int i = heldEmotes.Count - 1; i >= 0; i--)
        {
            var emote = heldEmotes[i];
            if (emote != null && targets.Contains(emote.transform as RectTransform))
                continue;

            if (emote != null)
                emote.SetTutorialHold(false);
            heldEmotes.RemoveAt(i);
        }

        foreach (var target in targets)
        {
            if (!target.TryGetComponent<GuestEmoteUI>(out var emote) || heldEmotes.Contains(emote))
                continue;

            emote.SetTutorialHold(true);
            heldEmotes.Add(emote);
        }
    }

    private bool CanComplete() => Step.completion switch
    {
        TutorialCompletionCondition.GuestPlaced => placementCount > placementAtStepStart,
        TutorialCompletionCondition.AllGuestsAssigned => board.AreAllGuestsAssigned(),
        TutorialCompletionCondition.GuestArrived => arrivalCount > consumedArrival,
        _ => false
    };

    private string ActionHint() => Step.completion switch
    {
        TutorialCompletionCondition.GuestPlaced => "Assign a guest",
        TutorialCompletionCondition.AllGuestsAssigned => "Assign all guests",
        TutorialCompletionCondition.GuestArrived => "Make room for an arriving guest",
        TutorialCompletionCondition.Submitted => "Submit when ready",
        _ => ""
    };

    private void Next()
    {
        if (!Active || !board.TutorialIdle || Time.frameCount <= changedFrame || (!IsManual && !missingTarget))
            return;
        if (missingTarget && !IsManual && current.condition != TutorialMechanic.Always)
            Finish(seen: false);
        else
            Advance();
    }

    private void Skip()
    {
        if (!Active || Time.frameCount <= changedFrame)
            return;
        board.CancelTutorialDrag();
        Finish(seen: true);
    }

    private void Advance()
    {
        if (++stepIndex >= current.sequence.steps.Count)
            Finish(seen: true);
        else
            ShowStep();
    }

    private void ShowStep()
    {
        changedFrame = Time.frameCount;
        placementAtStepStart = placementCount;
        missingTarget = false;
        EventSystem.current?.SetSelectedGameObject(null);
        panel.Show(current.sequence.speaker, Step.text);
        ResolveTargets(Step);
        UpdateEmoteHolds();
        panel.SetHighlights(targets);
        panel.SetControls(IsManual, ActionHint(), board.TutorialWaitingCount);
        if (voice != null)
            voice.Stop();
        if (Step.voice != null)
        {
            voice.clip = Step.voice;
            voice.Play();
        }
        if (board != null)
            board.RefreshTutorialPermissions();
    }

    private void Finish(bool seen)
    {
        if (!Active)
            return;
        var id = current.sequence.id;
        current = null;
        blockThroughFrame = Time.frameCount + 1;
        if (voice != null)
            voice.Stop();
        panel.Hide();
        targets.Clear();
        UpdateEmoteHolds();
        if (seen && progress != null)
            progress.MarkDialogueCompleted(id);
        if (board != null)
            board.RefreshTutorialPermissions();
    }

    internal void Cancel()
    {
        Finish(seen: false);
        pending?.Clear();
        enabled = false;
    }

    private void OnDisable() => Finish(seen: false);

    private void OnDestroy()
    {
        if (instance == this)
            instance = null;
        panel?.Destroy();
    }
}

