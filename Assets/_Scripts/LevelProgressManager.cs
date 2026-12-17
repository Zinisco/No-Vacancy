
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

    private const string RecordsKey = "CampaignRecords";
    private bool replay;
    public CampaignSession Session => isPlaytest ? CampaignSession.Inspector :
        replay ? CampaignSession.Replay : CampaignSession.Campaign;
    public int ActiveChapterIndex => currentChapterIndex;
    public int ActiveLevelNumber => currentLevelIndex + 1;
    public int ActiveSeed => currentPuzzleSeed;
    public int ConfiguredLevelCount => GetTotalLevelCount();
    public bool NarrativeCampaignCompleted => !isPlaytest && chapterCatalog != null &&
        chapterCatalog.IsNarrativeBoundary && ConfiguredContentCompleted;
    internal string SummaryHeading => chapterCatalog.Heading;
    internal string SummaryMessage => chapterCatalog.Message;

    // Only the scene handoff is transient. An unseen ending can be resumed after a restart.
    private enum CompletionRoute { None, Ending, Summary }
    private CompletionRoute completionRoute;
    internal bool EndingRequested => completionRoute == CompletionRoute.Ending;
    internal bool CanResumeEnding => chapterCatalog != null && chapterCatalog.Ending != null &&
        NarrativeCampaignCompleted && !ReadTutorialCompletion().ids.Contains(chapterCatalog.EndingId);

    internal bool ResumeEnding()
    {
        if (completionRoute != CompletionRoute.None || !CanResumeEnding ||
            !Application.CanStreamedLevelBeLoaded(gameplaySceneName))
            return false;
        replay = false;
        completionRoute = CompletionRoute.Ending;
        SceneManager.LoadScene(gameplaySceneName);
        return true;
    }

    internal System.Collections.IEnumerator PlayEnding(DialogueManager dialogue)
    {
        var sequence = chapterCatalog.Ending;
        string id = chapterCatalog.EndingId;
        bool finished = false;
        if (dialogue != null && sequence != null && dialogue.Play(sequence, () =>
        {
            MarkDialogueCompleted(id);
            finished = true;
        }))
        {
            while (dialogue != null && dialogue.IsPlaying)
                yield return null;
            if (!finished)
            {
                completionRoute = CompletionRoute.None;
                SceneManager.LoadScene("MainMenu");
                yield break;
            }
        }
        ShowSummary();
    }

    private void ShowSummary()
    {
        completionRoute = CompletionRoute.Summary;
        SceneManager.LoadScene("MainMenu");
    }

    internal bool ConsumeSummary()
    {
        bool show = completionRoute == CompletionRoute.Summary;
        completionRoute = CompletionRoute.None;
        return show && Session == CampaignSession.Campaign && ConfiguredContentCompleted;
    }

    public int CampaignMaximumStars => GetTotalLevelCount() * 5;
    public int ChapterMaximumStars(int chapter) => ChapterLength(chapter) * 5;

    internal int ChapterLength(int chapter) =>
        chapter >= 0 && chapter < Chapters.Count && Chapters[chapter] != null
            ? Mathf.Max(0, Chapters[chapter].levelCount) : 0;

    private IEnumerable<(int chapter, int number)> ConfiguredLevels()
    {
        for (int c = 0; c < Chapters.Count; c++)
            for (int n = 1; n <= ChapterLength(c); n++)
                yield return (c, n);
    }

    // Read a detached copy. Queries and failed launches never commit migration.
    private CampaignRecords ReadCampaign()
    {
        var ids = new HashSet<string>();
        for (int c = 0; c < Chapters.Count; c++)
            if (ChapterLength(c) > 0 && (string.IsNullOrWhiteSpace(Chapters[c].campaignId) ||
                !ids.Add(Chapters[c].campaignId)))
            {
                Debug.LogError("Every playable chapter needs a unique campaign ID.");
                return null;
            }

        string key = campaignSavePrefix + RecordsKey;
        if (PlayerPrefs.HasKey(key))
        {
            if (CampaignRecords.TryRead(PlayerPrefs.GetString(key), out var records))
                return records;

            Debug.LogError("Cannot read campaign records. The saved campaign was left unchanged.");
            return null;
        }

        var legacy = new CampaignRecords();
        int total = GetTotalLevelCount();
        int current = PlayerPrefs.GetInt(campaignSavePrefix + CurrentLevelKey, 0);
        int highest = PlayerPrefs.GetInt(campaignSavePrefix + HighestUnlockedKey, 0);
        int frontier = Mathf.Max(current >= 0 && current < total ? current : 0,
            highest >= 0 && highest < total ? highest : 0);
        int index = 0;
        foreach (var (c, n) in ConfiguredLevels())
        {
            int stars = PlayerPrefs.GetInt(campaignSavePrefix + StarKeyPrefix + index);
            if (stars < 1 || stars > 5)
                stars = 0;
            int seed = index == current ? PlayerPrefs.GetInt(campaignSavePrefix + PuzzleSeedKey) : 0;
            bool completed = index < frontier || stars > 0;
            if (completed || seed > 0)
            {
                var entry = legacy.Ensure(Chapters[c].campaignId, n);
                entry.completed = completed;
                entry.bestStars = stars;
                entry.seed = Mathf.Max(0, seed);
                entry.replacement = completed && seed <= 0;
            }
            index++;
        }
        return legacy;
    }

    private (int chapter, int number)? Destination(CampaignRecords records)
    {
        foreach (var (c, n) in ConfiguredLevels())
            if (records.Find(Chapters[c].campaignId, n)?.completed != true)
                return (c, n);
        return null;
    }

    public (int chapter, int number)? CampaignDestination =>
        ReadCampaign() is CampaignRecords data ? Destination(data) : null;
    public bool ConfiguredContentCompleted => GetTotalLevelCount() > 0 &&
        ReadCampaign() is CampaignRecords data && Destination(data) == null;

    public CampaignLevelState GetLevelState(int chapter, int number)
    {
        if (number < 1 || number > ChapterLength(chapter))
            return CampaignLevelState.Locked;
        var data = ReadCampaign();
        if (data == null)
            return CampaignLevelState.Locked;
        if (data.Find(Chapters[chapter].campaignId, number)?.completed == true)
            return CampaignLevelState.Completed;
        return Destination(data) == (chapter, number) ? CampaignLevelState.Available : CampaignLevelState.Locked;
    }

    private CampaignRecords.Entry Record(int chapter, int number) =>
        number >= 1 && number <= ChapterLength(chapter)
            ? ReadCampaign()?.Find(Chapters[chapter].campaignId, number) : null;

    public int? BestStars(int chapter, int number) =>
        Record(chapter, number) is { bestStars: > 0 } entry ? entry.bestStars : null;
    public int? SavedSeed(int chapter, int number) =>
        Record(chapter, number) is { seed: > 0 } entry ? entry.seed : null;
    public bool UsesReplacementPuzzle(int chapter, int number) =>
        Record(chapter, number)?.replacement == true;

    private (int completed, int stars) Totals(int? chapter)
    {
        var data = ReadCampaign();
        int count = 0, stars = 0;
        foreach (var (c, n) in ConfiguredLevels())
        {
            if (chapter.HasValue && chapter != c)
                continue;
            var entry = data?.Find(Chapters[c].campaignId, n);
            if (entry?.completed != true)
                continue;
            count++;
            stars += entry.bestStars;
        }
        return (count, stars);
    }

    public int CompletedLevelCount => Totals(null).completed;
    public int CampaignStars => Totals(null).stars;
    public int ChapterStars(int chapter) => Totals(chapter).stars;
    public int ChapterCompletedCount(int chapter) => Totals(chapter).completed;

    public bool HasCampaign => PlayerPrefs.HasKey(campaignSavePrefix + RecordsKey) ||
        PlayerPrefs.HasKey(campaignSavePrefix + CurrentLevelKey) ||
        PlayerPrefs.HasKey(campaignSavePrefix + PuzzleSeedKey) ||
        PlayerPrefs.HasKey(campaignSavePrefix + HighestUnlockedKey) ||
        PlayerPrefs.HasKey(campaignSavePrefix + TutorialCompletionKey) ||
        PlayerPrefs.HasKey(campaignSavePrefix + StarKeyPrefix + 0);

    internal int ChapterCount => Chapters.Count;
    internal string ChapterTitle(int chapter) => Chapters[chapter].chapterName;
    internal (int chapter, int number)? DirectoryReturn { get; private set; }
    internal void ClearDirectoryReturn() => DirectoryReturn = null;

    public void StartNewGame() => TryStartNewGame();

    internal bool TryStartNewGame()
    {
        if (isPlaytest || ReadCampaign() == null)
            return false;
        var fresh = new CampaignRecords();
        var first = Destination(fresh);
        return first.HasValue && Launch(fresh, first.Value.chapter, first.Value.number, reset: true);
    }

    public void ContinueGame() => TryContinue();

    internal bool TryContinue()
    {
        if (isPlaytest || !HasCampaign)
            return false;
        var data = ReadCampaign();
        var next = data == null ? null : Destination(data);
        return next.HasValue && Launch(data, next.Value.chapter, next.Value.number);
    }

    public bool TryReplay(int chapter, int number)
    {
        if (isPlaytest || number < 1 || number > ChapterLength(chapter))
            return false;
        var data = ReadCampaign();
        return data?.Find(Chapters[chapter].campaignId, number)?.completed == true &&
            Launch(data, chapter, number, replayLevel: true);
    }

    private bool Launch(CampaignRecords data, int chapter, int number, bool replayLevel = false, bool reset = false)
    {
        var entry = data.Ensure(Chapters[chapter].campaignId, number);
        if (entry.seed == 0 && replayLevel)
            entry.replacement = true;
        return CommitGeneratedLevel(chapter, number - 1, entry.seed > 0 ? entry.seed : CreateNewSeed(),
            !replayLevel, true, reset, records: data, replayLevel: replayLevel);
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

        if (CurrentLevelConfig == null || starsEarned < 1 || starsEarned > 5)
            return;
        var records = ReadCampaign();
        var entry = records?.Find(Chapters[currentChapterIndex].campaignId, ActiveLevelNumber);
        if (entry == null || entry.seed != currentPuzzleSeed)
            return;

        entry.completed = true;
        entry.bestStars = Mathf.Max(entry.bestStars, starsEarned);
        PlayerPrefs.SetInt(campaignSavePrefix + StarKeyPrefix + flatIndex, entry.bestStars);
        if (!replay)
            PlayerPrefs.SetInt(campaignSavePrefix + HighestUnlockedKey, Mathf.Max(
                PlayerPrefs.GetInt(campaignSavePrefix + HighestUnlockedKey),
                Mathf.Min(flatIndex + 1, GetTotalLevelCount() - 1)));
        SaveRecords(records);
    }

    public void ContinueToNextLevel()
    {
        if (completionRoute != CompletionRoute.None || DirectoryReturn.HasValue)
            return;
        if (isPlaytest)
        {
            if (currentLevelIndex + 1 < ChapterLength(currentChapterIndex))
                CommitGeneratedLevel(currentChapterIndex, currentLevelIndex + 1, CreateNewSeed(),
                    playtestDialogueEnabled, false);
            return;
        }

        var data = ReadCampaign();
        if (data == null || CurrentLevelConfig == null ||
            data.Find(Chapters[currentChapterIndex].campaignId, ActiveLevelNumber)?.completed != true)
            return;
        var next = Destination(data);
        if (replay)
        {
            DirectoryReturn = (currentChapterIndex, ActiveLevelNumber);
            SceneManager.LoadScene("MainMenu");
            return;
        }
        if (next.HasValue)
            Launch(data, next.Value.chapter, next.Value.number);
        else if (!ResumeEnding())
            ShowSummary();
    }

    private void LoadGeneratedLevel(int chapterIndex, int levelIndex, int seed, bool playIntro, bool saveProgress) =>
        CommitGeneratedLevel(chapterIndex, levelIndex, seed, playIntro, saveProgress);

    private bool CommitGeneratedLevel(int chapterIndex, int levelIndex, int seed, bool playIntro,
        bool saveProgress, bool resetTutorials = false, bool previewIntro = false, bool retry = false,
        CampaignRecords records = null, bool replayLevel = false)
    {
        if (chapterIndex < 0 || chapterIndex >= Chapters.Count || Chapters[chapterIndex] == null)
        {
            Debug.LogError("No chapter is configured for this progression entry.");
            return false;
        }

        ChapterConfig chapter = Chapters[chapterIndex];
        LevelGeneratorSettings settings = CreateSettingsForCurrentLevel(chapter, chapterIndex, levelIndex);
        if (settings == null)
            return false;

        // Migration keeps the original generator for every historical seed. An unseeded
        // legacy completion receives current rules only when its replacement is accepted.
        var saved = records?.Find(chapter.campaignId, levelIndex + 1);
        settings.legacyGeneration = saved is { seed: > 0, generatorVersion: 0 };

        LevelConfig generatedLevel;
        int attempts;
        try
        {
            if (!RuntimeLevelGenerator.TryGenerate(settings, seed, 300, out generatedLevel, out attempts, out string error))
            {
                Debug.LogError($"Could not generate chapter '{chapter.chapterName}' level {levelIndex + 1}. {error}");
                return false;
            }
        }
        finally
        {
            Destroy(settings);
        }

        if (records != null)
        {
            // One seed drives the entire rejection loop. Bind it to the accepted ordered data.
            var entry = records.Ensure(chapter.campaignId, levelIndex + 1);
            string fingerprint = Hash128.Compute(JsonUtility.ToJson(generatedLevel)).ToString();
            if (!string.IsNullOrEmpty(entry.fingerprint) && fingerprint != entry.fingerprint)
            {
                Destroy(generatedLevel);
                Debug.LogError("Saved puzzle no longer matches generated content. Campaign unchanged.");
                return false;
            }
            if (entry.seed == 0)
                entry.generatorVersion = 1;
            entry.seed = seed;
            entry.acceptedAttempt = attempts;
            entry.fingerprint = fingerprint;
        }

        if (!Application.CanStreamedLevelBeLoaded(gameplaySceneName))
        {
            Destroy(generatedLevel);
            Debug.LogError("Gameplay scene is unavailable. Campaign unchanged.");
            return false;
        }

        completionRoute = CompletionRoute.None;
        DirectoryReturn = null;
        LevelConfig previousLevel = CurrentLevelConfig;
        currentChapterIndex = chapterIndex;
        currentLevelIndex = levelIndex;
        currentPuzzleSeed = seed;
        CurrentLevelConfig = generatedLevel;
        allowLevelDialogue = playIntro;
        replay = replayLevel;
        suppressInteractiveTutorials = retry || replay;
        previewChapterIntroduction = previewIntro;

        if (resetTutorials && !isPlaytest)
        {
            PlayerPrefs.DeleteKey(campaignSavePrefix + TutorialCompletionKey);
            PlayerPrefs.DeleteKey(campaignSavePrefix + HighestUnlockedKey);
            for (int i = 0; i < GetTotalLevelCount(); i++)
                PlayerPrefs.DeleteKey(campaignSavePrefix + StarKeyPrefix + i);
        }

        if (saveProgress && !isPlaytest && records != null)
        {
            if (!replay)
            {
                PlayerPrefs.SetInt(campaignSavePrefix + CurrentLevelKey, GetCurrentFlatLevelIndex());
                PlayerPrefs.SetInt(campaignSavePrefix + PuzzleSeedKey, seed);
            }
            SaveRecords(records);
        }

        if (previousLevel != null)
            Destroy(previousLevel);

        SceneManager.LoadScene(gameplaySceneName);
        return true;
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

    private void SaveRecords(CampaignRecords records)
    {
        PlayerPrefs.SetString(campaignSavePrefix + RecordsKey, JsonUtility.ToJson(records));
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

        // Give this chapter's lessons priority over missed, explicitly continuing lessons.
        for (int i = currentChapterIndex; i >= 0; i--)
        {
            var source = Chapters[i];
            if (source == null || source.interactiveTutorials == null)
                continue;
            foreach (var entry in source.interactiveTutorials)
            {
                if (entry == null || entry.previewOnly || entry.sequence == null || !entry.sequence.IsPlayable ||
                    !source.IsValidTutorialLevel(entry.trigger, entry.level))
                    continue;
                if (i != currentChapterIndex)
                {
                    if (!entry.continueInLaterChapters)
                        continue;
                }
                else if (entry.level > level ||
                    (entry.trigger == TutorialTrigger.Milestone && entry.level != chapter.ActiveMilestoneStart(level)) ||
                    (entry.condition == TutorialMechanic.Always && !entry.startOnAdditionalArrival && entry.level != level))
                    continue;

                if (ChapterTutorial.IsPresent(entry.condition, CurrentLevelConfig) && queued.Add(entry.sequence.id))
                    result.Add(entry);
            }
        }
        return result;
    }

    internal void MarkDialogueCompleted(string id)
    {
        if (replay)
            return;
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
