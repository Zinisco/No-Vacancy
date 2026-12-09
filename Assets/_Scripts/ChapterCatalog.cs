using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "ChapterCatalog", menuName = "No Vacancy/Chapter Catalog")]
public sealed class ChapterCatalog : ScriptableObject
{
    [SerializeField] private List<ChapterConfig> chapters = new();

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
    }
}
