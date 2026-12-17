using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "ChapterCatalog", menuName = "No Vacancy/Chapter Catalog")]
public sealed class ChapterCatalog : ScriptableObject
{
    [SerializeField] private List<ChapterConfig> chapters = new();

    [Header("Completion for the specified final chapter")]
    [SerializeField] private string completionChapterId;
    [SerializeField] private string completionHeading;
    [SerializeField] private string completionMessage;
    [SerializeField] private bool narrativeEnding;
    [SerializeField] private string endingDialogueId;
    [SerializeField] private DialogueSequence endingDialogue;

    private ChapterConfig LastPlayable => chapters?.FindLast(c => c != null && c.levelCount > 0);
    private bool MatchesBoundary => !string.IsNullOrWhiteSpace(completionChapterId) &&
        LastPlayable?.campaignId == completionChapterId;
    internal string Heading => MatchesBoundary && !string.IsNullOrWhiteSpace(completionHeading)
        ? completionHeading : "All Available Levels Complete";
    internal string Message => MatchesBoundary ? completionMessage : "";
    internal bool IsNarrativeBoundary => MatchesBoundary && narrativeEnding;
    internal string EndingId => endingDialogueId;
    internal DialogueSequence Ending => IsNarrativeBoundary && ChapterDialogue.IsValidId(endingDialogueId) &&
        endingDialogue != null && endingDialogue.HasPlayableLines ? endingDialogue : null;

    public IReadOnlyList<ChapterConfig> Chapters => chapters;

    internal int IndexOf(ChapterConfig chapter) => chapters.IndexOf(chapter);

    private void OnValidate() => ValidateDialogue();

    [ContextMenu("Validate Dialogue IDs and References")]
    private void ValidateDialogue()
    {
        var ids = new HashSet<string>();
        if (chapters == null)
            return;
        foreach (var chapter in chapters)
            if (chapter != null)
                chapter.ValidateDialogue(ids);

        if (narrativeEnding && !MatchesBoundary)
            Debug.LogWarning($"{name}: Narrative ending must identify the final playable chapter.", this);
        if (endingDialogue != null)
        {
            if (!narrativeEnding || !ChapterDialogue.IsValidId(endingDialogueId) || !ids.Add(endingDialogueId))
                Debug.LogWarning($"{name}: Ending needs an enabled narrative boundary and a unique stable ID.", this);
            if (!endingDialogue.HasPlayableLines)
                Debug.LogWarning($"{name}: Ending has no playable lines.", this);
        }
    }
}
