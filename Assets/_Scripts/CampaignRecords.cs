using System;
using System.Collections.Generic;
using UnityEngine;

public enum CampaignLevelState { Locked, Available, Completed }
public enum CampaignSession { Campaign, Replay, Inspector }

// Level numbers are one-based within an immutable chapter ID. Catalog order controls access.
[Serializable]
internal sealed class CampaignRecords
{
    [Serializable]
    internal sealed class Entry
    {
        public string chapterId;
        public int level;
        public bool completed;
        public int bestStars; // Zero means unknown, including migrated completions.
        public int seed;
        public int generatorVersion; // Missing on pre-4.5A saves (version zero).
        public int acceptedAttempt;
        public string fingerprint;
        public bool replacement;
    }

    public int version = 1;
    public List<Entry> levels = new();

    internal Entry Find(string id, int level) =>
        levels.Find(x => x.chapterId == id && x.level == level);

    internal Entry Ensure(string id, int level)
    {
        var existing = Find(id, level);
        if (existing != null)
            return existing;

        var entry = new Entry { chapterId = id, level = level };
        levels.Add(entry);
        return entry;
    }

    internal static bool TryRead(string json, out CampaignRecords records)
    {
        records = null;
        try
        {
            var data = JsonUtility.FromJson<CampaignRecords>(json);
            if (data?.version != 1 || data.levels == null || data.levels.Count == 0)
                return false;

            var seen = new HashSet<(string, int)>();
            foreach (var entry in data.levels)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.chapterId) || entry.level < 1 ||
                    !seen.Add((entry.chapterId, entry.level)) || entry.bestStars < 0 || entry.bestStars > 5 ||
                    (!entry.completed && entry.bestStars != 0) || entry.seed < 0 ||
                    entry.generatorVersion < 0 || entry.generatorVersion > 1 || entry.acceptedAttempt < 0 ||
                    (entry.seed == 0 && (!entry.completed || entry.acceptedAttempt != 0)) ||
                    (entry.acceptedAttempt > 0) != !string.IsNullOrEmpty(entry.fingerprint))
                    return false;
            }
            records = data;
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
