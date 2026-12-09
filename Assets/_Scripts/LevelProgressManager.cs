
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class LevelProgressManager : MonoBehaviour
{
    public static LevelProgressManager Instance { get; private set; }

    public LevelConfig CurrentLevelConfig { get; private set; }


    [SerializeField] private string gameplaySceneName = "Game";
    [SerializeField] private ChapterCatalog chapterCatalog;

    private IReadOnlyList<ChapterConfig> Chapters => chapterCatalog != null
        ? chapterCatalog.Chapters
        : System.Array.Empty<ChapterConfig>();

    private const string HighestUnlockedKey = "HighestUnlockedLevel";
    private const string StarKeyPrefix = "LevelStars_";
    private const string CurrentLevelKey = "CurrentStoryLevel";
    private const string PuzzleSeedKey = "CurrentPuzzleSeed";
    private const string TutorialCompletionKey = "TutorialCompletion";

    [System.Serializable]
    private sealed class TutorialCompletion
    {
        public List<string> ids = new();
    }

    private bool allowLevelDialogue;
    private bool suppressInteractiveTutorials;
    private bool playtestDialogueEnabled;
    private bool previewChapterIntroduction;
    private readonly HashSet<string> playtestDialogueSeen = new();

    private int currentChapterIndex;
    private int currentLevelIndex;
    private int currentPuzzleSeed;
    private bool isPlaytest;
    // Tests use a temporary key namespace. Normal play uses the existing keys.
    private string campaignSavePrefix = "";
    private readonly Dictionary<int, int> playtestStars = new();
    private int highestUnlockedPlaytestLevel;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    public void EndPlaytest()
    {
        if (!isPlaytest)
            return;

        // Release the singleton before MainMenu creates its campaign manager.
        Instance = null;
        Destroy(CurrentLevelConfig);
        Destroy(gameObject);
    }

    public void StartNewGame()
    {
        LoadLevelAtFlatIndex(0, CreateNewSeed(), playIntro: true, saveProgress: true, resetTutorials: true);
    }

    public void ContinueGame()
    {
        int savedLevel = PlayerPrefs.GetInt(campaignSavePrefix + CurrentLevelKey, 0);
        int savedSeed = PlayerPrefs.GetInt(campaignSavePrefix + PuzzleSeedKey, 0);
        bool validSavedLevel = savedLevel >= 0 && savedLevel < GetTotalLevelCount();
        LoadLevelAtFlatIndex(validSavedLevel ? savedLevel : 0, savedSeed == 0 ? CreateNewSeed() : savedSeed,
            playIntro: true, saveProgress: savedSeed == 0 || !validSavedLevel);
    }

    public void RetryCurrentLevel()
    {
        suppressInteractiveTutorials = true;
        if (CurrentLevelConfig != null)
        {
            allowLevelDialogue = false;
            SceneManager.LoadScene(gameplaySceneName);
            return;
        }

        CommitGeneratedLevel(currentChapterIndex, currentLevelIndex, currentPuzzleSeed == 0 ? CreateNewSeed() : currentPuzzleSeed,
            playIntro: false, saveProgress: false, retry: true);
    }

    public void CompleteCurrentLevel(int starsEarned)
    {
        int flatIndex = GetCurrentFlatLevelIndex();

        if (isPlaytest)
        {
            playtestStars.TryGetValue(flatIndex, out int bestStars);
            playtestStars[flatIndex] = Mathf.Max(bestStars, starsEarned);
            int lastLevelInChapter = flatIndex - currentLevelIndex + Chapters[currentChapterIndex].levelCount - 1;
            highestUnlockedPlaytestLevel = Mathf.Max(highestUnlockedPlaytestLevel, Mathf.Min(flatIndex + 1, lastLevelInChapter));
            return;
        }

        SaveBestStars(flatIndex, starsEarned);
        UnlockNextLevel(flatIndex);
    }

    public void ContinueToNextLevel()
    {
        int nextFlatIndex = GetCurrentFlatLevelIndex() + 1;

        if (nextFlatIndex >= GetTotalLevelCount() ||
            (isPlaytest && currentLevelIndex + 1 >= Chapters[currentChapterIndex].levelCount))
        {
            Debug.Log("All story levels completed!");
            return;
        }

        LoadLevelAtFlatIndex(nextFlatIndex, CreateNewSeed(), playIntro: !isPlaytest || playtestDialogueEnabled, saveProgress: true);
    }

    private void LoadLevelAtFlatIndex(int flatIndex, int seed, bool playIntro, bool saveProgress, bool resetTutorials = false)
    {
        for (int chapterIndex = 0; chapterIndex < Chapters.Count; chapterIndex++)
        {
            int levelCount = Chapters[chapterIndex] != null ? Mathf.Max(0, Chapters[chapterIndex].levelCount) : 0;
            if (flatIndex < levelCount)
            {
                CommitGeneratedLevel(chapterIndex, flatIndex, seed, playIntro, saveProgress, resetTutorials);
                return;
            }

            flatIndex -= levelCount;
        }

        Debug.LogError("No chapter or level is configured for this progression entry.");
    }

    private void LoadGeneratedLevel(int chapterIndex, int levelIndex, int seed, bool playIntro, bool saveProgress) =>
        CommitGeneratedLevel(chapterIndex, levelIndex, seed, playIntro, saveProgress);

    private void CommitGeneratedLevel(int chapterIndex, int levelIndex, int seed, bool playIntro,
        bool saveProgress, bool resetTutorials = false, bool previewIntro = false, bool retry = false)
    {
        if (chapterIndex < 0 || chapterIndex >= Chapters.Count || Chapters[chapterIndex] == null)
        {
            Debug.LogError("No chapter is configured for this progression entry.");
            return;
        }

        ChapterConfig chapter = Chapters[chapterIndex];
        LevelGeneratorSettings settings = CreateSettingsForCurrentLevel(chapter, chapterIndex, levelIndex);
        if (settings == null)
            return;

        LevelConfig generatedLevel;
        try
        {
            if (!RuntimeLevelGenerator.TryGenerate(settings, seed, 300, out generatedLevel, out _, out string error))
            {
                Debug.LogError($"Could not generate chapter '{chapter.chapterName}' level {levelIndex + 1}. {error}");
                return;
            }
        }
        finally
        {
            Destroy(settings);
        }

        LevelConfig previousLevel = CurrentLevelConfig;
        currentChapterIndex = chapterIndex;
        currentLevelIndex = levelIndex;
        currentPuzzleSeed = seed;
        CurrentLevelConfig = generatedLevel;
        allowLevelDialogue = playIntro;
        suppressInteractiveTutorials = retry;
        previewChapterIntroduction = previewIntro;

        if (resetTutorials && !isPlaytest)
            PlayerPrefs.DeleteKey(campaignSavePrefix + TutorialCompletionKey);

        if (saveProgress)
            SaveCurrentProgress();

        if (previousLevel != null)
            Destroy(previousLevel);

        SceneManager.LoadScene(gameplaySceneName);
    }

    private LevelGeneratorSettings CreateSettingsForCurrentLevel(ChapterConfig chapter, int chapterIndex, int levelIndex)
    {
        if (chapter.baseGeneratorSettings == null)
        {
            Debug.LogError(
                $"Chapter '{chapter.chapterName}' has no base generator settings.");
            return null;
        }

        LevelGeneratorSettings settings =
            Instantiate(chapter.baseGeneratorSettings);

        // Create an independent ruleset so we never modify
        // the original ScriptableObject's nested lists.
        LevelRuleset baseRules = settings.ruleset;

        if (baseRules == null)
        {
            Debug.LogError("Base generator settings have no ruleset.");
            Destroy(settings);
            return null;
        }

        settings.ruleset = new LevelRuleset
        {
            allowFloorPreferences = baseRules.allowFloorPreferences,
            allowAdjacencyRules = baseRules.allowAdjacencyRules,
            allowBehaviorTraits = baseRules.allowBehaviorTraits,
            allowRequirements = baseRules.allowRequirements,

            allowedTraits = baseRules.allowedTraits != null
                ? new List<RoomTrait>(baseRules.allowedTraits)
                : new List<RoomTrait>(),

            allowedBehaviors = baseRules.allowedBehaviors != null
                ? new List<GuestBehaviorTrait>(baseRules.allowedBehaviors)
                : new List<GuestBehaviorTrait>(),

            allowedRequirements = baseRules.allowedRequirements != null
                ? new List<GuestRequirement>(baseRules.allowedRequirements)
                : new List<GuestRequirement>()
        };

        // Find the latest difficulty milestone for this level.
        LevelDifficultyStep activeStep = null;
        int highestStartingLevel = 0;
        int chapterLevel = levelIndex + 1;

        if (chapter.difficultySteps != null)
        {
            foreach (LevelDifficultyStep step in chapter.difficultySteps)
            {
                if (step == null)
                    continue;

                if (step.startingLevel <= chapterLevel &&
                    step.startingLevel >= highestStartingLevel)
                {
                    activeStep = step;
                    highestStartingLevel = step.startingLevel;
                }
            }
        }

        // Difficulty values are replaced by the active milestone.
        if (activeStep != null)
        {
            settings.guestCount = activeStep.guestCount;

            settings.minPreferencesPerGuest =
                activeStep.minPreferencesPerGuest;

            settings.maxPreferencesPerGuest =
                Mathf.Max(
                    activeStep.minPreferencesPerGuest,
                    activeStep.maxPreferencesPerGuest);


            settings.closedRoomRules = new List<ClosedRoomRule>();

            settings.requiredGuestInteractions = new List<GuestInteractionType>();

            if (activeStep.requiredGuestInteractions != null)
            {
                settings.requiredGuestInteractions.AddRange(
                    activeStep.requiredGuestInteractions
                );
            }

            if (activeStep.closedRoomRules != null)
            {
                foreach (ClosedRoomRule rule in activeStep.closedRoomRules)
                {
                    if (rule == null)
                        continue;

                    settings.closedRoomRules.Add(new ClosedRoomRule
                    {
                        floorIndex = rule.floorIndex,
                        closedRoomCount = rule.closedRoomCount
                    });
                }
            }

        }

        // Unlocks accumulate from previous chapters and
        // earlier levels in the current chapter.
        for (int c = 0; c <= chapterIndex; c++)
        {
            ChapterConfig sourceChapter = Chapters[c];

            if (sourceChapter == null)
                continue;

            if (c < chapterIndex && sourceChapter.baseGeneratorSettings != null)
                MergeRuleset(settings.ruleset, sourceChapter.baseGeneratorSettings.ruleset);

            if (sourceChapter.difficultySteps == null)
                continue;

            int lastUnlockedLevel = c < chapterIndex ? sourceChapter.levelCount : chapterLevel;
            foreach (LevelDifficultyStep step in sourceChapter.difficultySteps)
            {
                if (step != null && step.startingLevel <= lastUnlockedLevel)
                    ApplyUnlocks(settings.ruleset, step);
            }
        }

        return settings;
    }


    private int CreateNewSeed()
    {
        return Random.Range(1, int.MaxValue);
    }

    private void SaveCurrentProgress()
    {
        if (isPlaytest)
            return;

        PlayerPrefs.SetInt(
            campaignSavePrefix + CurrentLevelKey, GetCurrentFlatLevelIndex());

        PlayerPrefs.SetInt(
            campaignSavePrefix + PuzzleSeedKey, currentPuzzleSeed);

        PlayerPrefs.Save();
    }

    private int GetTotalLevelCount()
    {
        int count = 0;

        foreach (ChapterConfig chapter in Chapters)
        {
            if (chapter != null)
                count += Mathf.Max(0, chapter.levelCount);
        }

        return count;
    }

    private int GetCurrentFlatLevelIndex()
    {
        int index = 0;

        for (int c = 0; c < currentChapterIndex; c++)
        {
            if (Chapters[c] != null)
                index += Mathf.Max(0, Chapters[c].levelCount);
        }

        return index + currentLevelIndex;
    }

    private void SaveBestStars(int levelIndex, int starsEarned)
    {
        int currentBest = PlayerPrefs.GetInt(
            campaignSavePrefix + StarKeyPrefix + levelIndex, 0);

        if (starsEarned > currentBest)
        {
            PlayerPrefs.SetInt(
                campaignSavePrefix + StarKeyPrefix + levelIndex, starsEarned);

            PlayerPrefs.Save();
        }
    }

    internal IReadOnlyList<ChapterDialogue> GetLevelDialogue()
    {
        var result = new List<ChapterDialogue>();
        if (!allowLevelDialogue || CurrentLevelConfig == null ||
            currentChapterIndex < 0 || currentChapterIndex >= Chapters.Count)
            return result;

        var chapter = Chapters[currentChapterIndex];
        if (chapter == null)
            return result;

        int level = currentLevelIndex + 1;
        var seen = isPlaytest ? playtestDialogueSeen : new HashSet<string>(ReadTutorialCompletion().ids);
        var queued = new HashSet<string>(seen);

        if (currentChapterIndex == 0 && level == 1 && queued.Add(ChapterDialogue.TitleCardId))
            result.Add(new ChapterDialogue(ChapterDialogue.TitleCardId, null));

        void Add(string id, DialogueSequence sequence)
        {
            if (ChapterDialogue.IsValidId(id) && sequence != null && sequence.HasPlayableLines && queued.Add(id))
                result.Add(new ChapterDialogue(id, sequence));
        }

        if (level == 1 || previewChapterIntroduction)
            Add(chapter.chapterIntroductionId, chapter.chapterIntroduction);

        int milestone = chapter.ActiveMilestoneStart(level);
        if (chapter.tutorials != null)
        {
            foreach (var tutorial in chapter.tutorials)
            {
                if (tutorial == null || !chapter.IsValidTutorialLevel(tutorial) || tutorial.level > level ||
                    (tutorial.trigger == TutorialTrigger.Milestone && tutorial.level != milestone) ||
                    (tutorial.condition == TutorialMechanic.Always && tutorial.level != level))
                    continue;

                if (tutorial.IsPresent(CurrentLevelConfig))
                    Add(tutorial.id, tutorial.sequence);
            }
        }
        return result;
    }

    internal List<InteractiveTutorialEntry> GetInteractiveTutorials(TutorialSequence testPreview)
    {
        var result = new List<InteractiveTutorialEntry>();
        if (suppressInteractiveTutorials || CurrentLevelConfig == null ||
            currentChapterIndex < 0 || currentChapterIndex >= Chapters.Count)
            return result;

        var chapter = Chapters[currentChapterIndex];
        if (chapter == null)
            return result;

        var queued = isPlaytest ? new HashSet<string>(playtestDialogueSeen) : new HashSet<string>(ReadTutorialCompletion().ids);
        int level = currentLevelIndex + 1;
        if (isPlaytest && testPreview != null && testPreview.IsPlayable && queued.Add(testPreview.id))
            result.Add(new InteractiveTutorialEntry { sequence = testPreview, level = level });

        int milestone = chapter.ActiveMilestoneStart(level);
        if (chapter.interactiveTutorials == null)
            return result;

        foreach (var entry in chapter.interactiveTutorials)
        {
            if (entry == null || entry.sequence == null || !entry.sequence.IsPlayable ||
                !chapter.IsValidTutorialLevel(entry.trigger, entry.level) || entry.level > level ||
                (entry.trigger == TutorialTrigger.Milestone && entry.level != milestone) ||
                (entry.condition == TutorialMechanic.Always && entry.level != level) ||
                !ChapterTutorial.IsPresent(entry.condition, CurrentLevelConfig) || !queued.Add(entry.sequence.id))
                continue;
            result.Add(entry);
        }
        return result;
    }

    internal void MarkDialogueCompleted(string id)
    {
        if (isPlaytest)
        {
            playtestDialogueSeen.Add(id);
            return;
        }

        var completion = ReadTutorialCompletion();
        if (completion.ids.Contains(id))
            return;

        completion.ids.Add(id);
        PlayerPrefs.SetString(campaignSavePrefix + TutorialCompletionKey, JsonUtility.ToJson(completion));
        PlayerPrefs.Save();
    }

    private TutorialCompletion ReadTutorialCompletion()
    {
        string value = PlayerPrefs.GetString(campaignSavePrefix + TutorialCompletionKey);
        if (string.IsNullOrEmpty(value))
            return new TutorialCompletion();

        try
        {
            var completion = JsonUtility.FromJson<TutorialCompletion>(value);
            if (completion?.ids != null)
                return completion;
        }
        catch (System.ArgumentException)
        {
            // An invalid tutorial record must not prevent opening an otherwise valid campaign.
        }
        return new TutorialCompletion();
    }

    private void UnlockNextLevel(int currentLevel)
    {
        int nextLevel = currentLevel + 1;

        if (nextLevel >= GetTotalLevelCount())
            return;

        int highestUnlocked = PlayerPrefs.GetInt(
            campaignSavePrefix + HighestUnlockedKey, 0);

        if (nextLevel > highestUnlocked)
        {
            PlayerPrefs.SetInt(
                campaignSavePrefix + HighestUnlockedKey, nextLevel);

            PlayerPrefs.Save();
        }
    }

    public void StartTestLevel(ChapterConfig chapter, int levelNumber, bool skipIntro, bool previewIntro = false)
    {
        int chapterIndex = chapterCatalog != null && chapter != null ? chapterCatalog.IndexOf(chapter) : -1;
        if (chapterIndex < 0 || chapter.levelCount <= 0)
        {
            Debug.LogError("Select a playable Test Chapter from the shared chapter catalog.");
            return;
        }

        isPlaytest = true;
        int levelIndex = Mathf.Clamp(levelNumber - 1, 0, chapter.levelCount - 1);
        playtestDialogueEnabled = !skipIntro;
        CommitGeneratedLevel(chapterIndex, levelIndex, CreateNewSeed(), playIntro: playtestDialogueEnabled,
            saveProgress: false, previewIntro: playtestDialogueEnabled && previewIntro);
    }

    private void ApplyUnlocks(
        LevelRuleset rules,
        LevelDifficultyStep step)
    {
        if (step.unlockRoomTraits != null)
        {
            foreach (RoomTrait trait in step.unlockRoomTraits)
            {
                if (!rules.allowedTraits.Contains(trait))
                    rules.allowedTraits.Add(trait);
            }
        }

        if (step.unlockBehaviors != null)
        {
            foreach (GuestBehaviorTrait behavior in step.unlockBehaviors)
            {
                if (!rules.allowedBehaviors.Contains(behavior))
                    rules.allowedBehaviors.Add(behavior);
            }
        }

        if (step.unlockRequirements != null)
        {
            foreach (GuestRequirement requirement in step.unlockRequirements)
            {
                if (!rules.allowedRequirements.Contains(requirement))
                    rules.allowedRequirements.Add(requirement);
            }
        }

        if (step.unlockFloorPreferences)
            rules.allowFloorPreferences = true;

        if (step.unlockAdjacencyRules)
            rules.allowAdjacencyRules = true;

        if (step.unlockBehaviorTraits)
            rules.allowBehaviorTraits = true;

        if (step.unlockGuestRequirements)
            rules.allowRequirements = true;
    }


    private void MergeRuleset(
        LevelRuleset target,
        LevelRuleset source)
    {
        if (source == null)
            return;

        target.allowFloorPreferences |= source.allowFloorPreferences;
        target.allowAdjacencyRules |= source.allowAdjacencyRules;
        target.allowBehaviorTraits |= source.allowBehaviorTraits;
        target.allowRequirements |= source.allowRequirements;

        if (source.allowedTraits != null)
        {
            foreach (RoomTrait trait in source.allowedTraits)
            {
                if (!target.allowedTraits.Contains(trait))
                    target.allowedTraits.Add(trait);
            }
        }

        if (source.allowedBehaviors != null)
        {
            foreach (GuestBehaviorTrait behavior in source.allowedBehaviors)
            {
                if (!target.allowedBehaviors.Contains(behavior))
                    target.allowedBehaviors.Add(behavior);
            }
        }

        if (source.allowedRequirements != null)
        {
            foreach (GuestRequirement requirement in source.allowedRequirements)
            {
                if (!target.allowedRequirements.Contains(requirement))
                    target.allowedRequirements.Add(requirement);
            }
        }
    }
}
