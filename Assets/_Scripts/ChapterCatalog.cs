using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "ChapterCatalog", menuName = "No Vacancy/Chapter Catalog")]
public sealed class ChapterCatalog : ScriptableObject
{
    [SerializeField] private List<ChapterConfig> chapters = new();

    public IReadOnlyList<ChapterConfig> Chapters => chapters;

    internal int IndexOf(ChapterConfig chapter) => chapters.IndexOf(chapter);
}
