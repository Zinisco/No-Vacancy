using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    // GameManager is the main brain of the puzzle scene.
    // It does not represent one card or one room.
    // Instead, it coordinates everything:
    //
    // - Creates rooms from LevelConfig
    // - Creates guest cards from LevelConfig
    // - Draws cards into the hand
    // - Handles left/right clicks on cards and rooms
    // - Moves cards between hand and rooms
    // - Swaps cards
    // - Checks if guests are correctly placed
    // - Updates UI/debug text

    [Header("Prefabs")]
    [SerializeField] private GuestCard guestCardPrefab;

    [Header("Intro Timing")]
    [SerializeField] private float introSilentDelay = 2f;

    [Header("Intro Audio")]
    [SerializeField] private AudioSource introAudioSource;
    [SerializeField] private AudioClip phoneRingingClip;

    [Header("Call Music")]
    [SerializeField] private AudioSource callMusicSource;
    [SerializeField] private AudioClip callMusicClip;


    [Header("Board")]
    [SerializeField] private RoomSlot roomSlotPrefab;
    [SerializeField] private RoomSlot elevatorSlotPrefab;
    [SerializeField] private Transform roomGridParent;
    [SerializeField] private List<RoomSlot> roomSlots = new();

    [Header("Managers")]
    [SerializeField] private HandManager handManager;
    [SerializeField] private CardAnimationController cardAnimationController;
    [SerializeField] private GameUIController gameUIController;

    [Header("Level Data")]
    [SerializeField] private LevelConfig levelConfig;

    [Header("Play Mode Testing")]
    [SerializeField] private ChapterConfig testChapter;

    [SerializeField] private bool skipIntroDuringTesting = true;
    [Tooltip("Include the chapter introduction when directly playtesting after Level 1.")]
    [SerializeField] private bool previewChapterIntroduction;

    [Header("Playtesting")]
    [SerializeField] private bool enableLevelPlaytesting = false;
    [SerializeField] private int testLevelNumber = 1;

    private static int testPuzzleSeed;
    private static bool hasTestPuzzleSeed;

    [Header("Draw Settings")]
    [SerializeField] private int drawAmountPerRefill = 3;
    [SerializeField] private float drawStaggerDelay = 0.03f;

    private int nextCardId = 0;
    private Queue<LevelGuestEntry> guestQueue = new();

    private GuestCard selectedCard;
    private RoomSlot selectedRoomSlot;
    private bool isBusy;
    private bool levelSubmitted;
    private GuestCard draggingCard;

    [SerializeField] private TutorialSequence playtestTutorialPreview;
    private TutorialController tutorial;
    internal IReadOnlyList<RoomSlot> TutorialRooms => roomSlots;
    internal HandManager TutorialHand => handManager;
    internal RectTransform TutorialSubmit => gameUIController != null ? gameUIController.TutorialSubmit : null;
    internal int TutorialWaitingCount => guestQueue.Count;
    internal bool TutorialIdle => gameStarted && !isBusy && draggingCard == null;
    internal void RefreshTutorialPermissions()
    {
        gameUIController?.HideTooltip();
        RefreshSubmitButtonState();
    }
    internal bool IsDragging => draggingCard != null;
    internal void CancelActiveDrag() => draggingCard?.OnCancel(null);

    private bool gameStarted;
    private Coroutine openingDialogue;
    private bool CanInteract => gameStarted && !DialogueManager.BlocksGameInput &&
        !isBusy && !levelSubmitted && draggingCard == null && (tutorial == null || tutorial.CanPlay);

    #region Unity Lifecycle




    private void Start()
    {
        LevelProgressManager manager = LevelProgressManager.Instance;
        if (manager != null && manager.EndingRequested)
        {
            // Reuse this scene's story canvas and voice source without starting a puzzle.
            StartCoroutine(manager.PlayEnding(DialogueManager.Instance));
            return;
        }

        if (manager == null && testChapter != null && levelConfig == null)
        {
            Debug.LogError("GameScene needs a LevelProgressManager with the shared chapter catalog for playtesting.");
            return;
        }

        // Only generate a test puzzle if one doesn't
        // already exist. This prevents an infinite reload loop.
        if (manager != null && manager.CurrentLevelConfig == null)
        {
            if (testChapter != null)
            {
                manager.StartTestLevel(
                    testChapter,
                    enableLevelPlaytesting ? testLevelNumber : 1,
                    skipIntroDuringTesting, previewChapterIntroduction);

                return;
            }

            Debug.LogError(
                "LevelProgressManager has no generated puzzle. " +
                "Assign a Test Chapter or start through the main menu.");

            return;
        }

        // Retrieve the generated puzzle.
        if (manager != null)
        {
            levelConfig = manager.CurrentLevelConfig;
        }

        if (!ValidateReferences())
            return;

        InitializeRooms();

        var dialogue = DialogueManager.Instance;
        var entries = manager != null ? manager.GetLevelDialogue() : null;
        if (dialogue == null || entries == null || entries.Count == 0)
            StartGame();
        else
            openingDialogue = StartCoroutine(PlayOpeningDialogue(manager, dialogue, entries));
    }

    private IEnumerator PlayOpeningDialogue(LevelProgressManager manager, DialogueManager dialogue,
        IReadOnlyList<ChapterDialogue> entries)
    {
        foreach (var entry in entries)
        {
            if (dialogue == null || !dialogue.isActiveAndEnabled)
                break;

            void Completed()
            {
                if (manager != null)
                    manager.MarkDialogueCompleted(entry.Id);
            }

            bool started = entry.IsTitleCard
                ? dialogue.PlayTitleCard(IntroTextSequenceUI.Instance, introAudioSource, phoneRingingClip,
                    introSilentDelay, Completed)
                : dialogue.Play(entry.Sequence, Completed, callMusicSource, callMusicClip);
            if (!started)
                continue;

            while (dialogue != null && dialogue.IsPlaying)
                yield return null;
        }

        while (DialogueManager.BlocksGameInput)
            yield return null;

        openingDialogue = null;
        StartGame();
    }

    private void OnDisable()
    {
        tutorial?.Cancel();
        if (openingDialogue == null)
            return;

        StopCoroutine(openingDialogue);
        openingDialogue = null;
        DialogueManager.Instance?.Cancel();
    }


    // Handle deselection when clicking outside of cards/rooms.
    private void Update()
    {
        if (!CanInteract)
            return;

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            if (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject())
            {
                DeselectCurrentSelection();
            }
        }
    }

    #endregion

    #region Setup

    // Validate that all necessary references are assigned in the inspector.
    private bool ValidateReferences()
    {
        if (handManager == null)
        {
            Log("Missing HandManager.");
            return false;
        }

        if (cardAnimationController == null)
        {
            Log("Missing CardAnimationController.");
            return false;
        }

        if (levelConfig == null)
        {
            Log("Missing LevelConfig.");
            return false;
        }

        if (roomSlotPrefab == null || roomGridParent == null)
        {
            Log("Missing RoomSlot prefab or RoomGrid parent.");
            return false;
        }

        return true;
    }

    // Clear existing rooms and create new ones based on the LevelConfig.
    // Also applies traits to rooms based on their adjacency to elevators.
    private void InitializeRooms()
    {
        roomSlots.Clear();

        for (int i = roomGridParent.childCount - 1; i >= 0; i--)
        {
            Destroy(roomGridParent.GetChild(i).gameObject);
        }

        for (int i = 0; i < levelConfig.rooms.Count; i++)
        {
            SpawnRoomSlot(levelConfig.rooms[i]);
        }

        ApplyElevatorAdjacencyTraits();
        var firstFloor = roomSlots.FirstOrDefault(room => !room.IsElevator && room.FloorIndex == 1);
        if (firstFloor != null)
            TraitTooltipPanel.Instance?.SetHotelBoundary(firstFloor.transform as RectTransform);

        foreach (var floor in roomSlots.Where(room => !room.IsElevator).GroupBy(room => room.FloorIndex))
        {
            var edges = PuzzleRules.StairEdges(floor, room => room.ColumnIndex);
            foreach (var room in floor)
            {
                if (room == edges.Left || room == edges.Right)
                    room.AddTrait(RoomTrait.NearStairs);
                else
                    room.RemoveTrait(RoomTrait.NearStairs);
            }

            edges.Left.AddStaircase(-1);
            edges.Right.AddStaircase(1);
        }
    }

    // Start the game by filling the guest queue, setting hand size, and drawing starting cards.
    private void StartGame()
    {
        if (gameStarted)
            return;
        if (levelConfig.rooms.Count == 0)
        {
            Log("LevelConfig has no rooms.");
            return;
        }

        if (levelConfig.guests.Count == 0)
        {
            Log("LevelConfig has no guests.");
            return;
        }

        guestQueue.Clear();
        for (int i = 0; i < levelConfig.guests.Count; i++)
        {
            guestQueue.Enqueue(levelConfig.guests[i]);
        }

        nextCardId = 0;

        gameStarted = true;
        int roomCount = GetGuestRoomSlotCount();
        StartCoroutine(DrawCardsRoutine(levelConfig.guests.Count, initial: true));

        RefreshSubmitButtonState();

        Log($"Game started. Rooms: {roomCount}, Refill threshold: {handManager.RefillThreshold}");
    }

    // Spawn a RoomSlot or ElevatorSlot based on the provided LevelRoomEntry data.
    private void SpawnRoomSlot(LevelRoomEntry roomData)
    {
        if (roomData == null)
            return;

        RoomSlot prefabToSpawn = roomData.slotType == SlotType.Elevator
            ? elevatorSlotPrefab
            : roomSlotPrefab;

        if (prefabToSpawn == null)
        {
            Log(roomData.slotType == SlotType.Elevator
                ? "Missing ElevatorSlot prefab."
                : "Missing RoomSlot prefab.");
            return;
        }

        RoomSlot newSlot = Instantiate(prefabToSpawn, roomGridParent);
        newSlot.Initialize(this, roomData);
        roomSlots.Add(newSlot);
    }

    #endregion

    #region Public Input Entry Points

    // Called by UI buttons or other scripts to draw cards into the hand.
    public void DrawCards(int amount) 
    {
        if (!CanInteract)
            return;

        StartCoroutine(DrawCardsRoutine(amount));
    }

    // Draw cards up to the specified refill amount.
    public void RefillHand() 
    {
        DrawCards(drawAmountPerRefill);
    }


    // Called by GuestCard when it detects a left-click on itself.
    public void OnGuestCardLeftClicked(GuestCard card)
    {
        if (card != null && tutorial != null && tutorial.Active && !tutorial.CanPlay &&
            !DialogueManager.BlocksGameInput)
        {
            gameUIController?.ShowGuestTooltip(card);
            return;
        }
        if (card == null || !CanInteract)
            return;

        if (selectedCard == null)
        {
            SelectCard(card);
            return;
        }

        if (selectedCard == card)
        {
            DeselectCurrentSelection();
            return;
        }

        StartCoroutine(HandleCardToCardInteraction(selectedCard, card));
    }

    // Called by GuestCard when it detects a right-click on itself.
    public void OnGuestCardRightClicked(GuestCard card) 
    {
        if (card == null || !CanInteract)
            return;

        if (card.CurrentLocationType == CardLocationType.Room && card.CurrentRoom != null)
        {
            StartCoroutine(ReturnRoomCardToHand(card.CurrentRoom));
        }
    }

    // Called by RoomSlot when it detects a left-click on itself.
    public void OnRoomLeftClicked(RoomSlot room) 
    {
        if (room != null && tutorial != null && tutorial.Active && !tutorial.CanPlay &&
            !DialogueManager.BlocksGameInput && !levelSubmitted)
        {
            gameUIController?.ShowRoomTooltip(room);
            return;
        }
        if (room == null || !CanInteract)
            return;

        if (!room.CanAcceptGuest)
        {
            SelectRoomSlot(room);
            if (room.IsElevator && room.IsBrokenElevator)
                Log("The elevator is broken.");
            else if (room.IsClosed)
                Log("This room is closed off.");
            else if (room.IsElevator)
                Log("You can't place a guest in the elevator.");
            else
                Log("You can't place a guest here.");
            return;
        }

        if (!room.HasCard())
        {
            if (selectedCard != null)
            {
                StartCoroutine(HandleEmptyRoomInteraction(room));
                return;
            }

            SelectRoomSlot(room);
            return;
        }

        OnGuestCardLeftClicked(room.CurrentCard);
    }

    // Called by RoomSlot when it detects a right-click on itself.
    public void OnRoomRightClicked(RoomSlot room) 
    {
        if (room == null || !CanInteract)
            return;

        if (!room.CanAcceptGuest)
            return;

        if (room.HasCard())
        {
            StartCoroutine(ReturnRoomCardToHand(room));
        }
    }

    #endregion

    #region Selection

    // Handles selecting a card, showing its tooltip, and deselecting if the same card is clicked again.
    public void SelectCard(GuestCard card)
    {
        if (card == null)
            return;

        selectedRoomSlot = null;

        if (selectedCard == card)
        {
            DeselectCurrentSelection();
            Log($"Deselected {card.DisplayName}");
            return;
        }

        if (selectedCard != null)
            selectedCard.SetSelected(false);

        selectedCard = card;
        selectedCard.SetSelected(true);

        gameUIController?.ShowGuestTooltip(card);

        string location = card.CurrentLocationType == CardLocationType.Room && card.CurrentRoom != null
            ? card.CurrentRoom.GetHolderName()
            : "Hand";

        Log($"Selected {card.DisplayName} from {location}");
    }

    // Handles selecting a room slot, showing its tooltip, and deselecting if the same slot is clicked again.
    private void SelectRoomSlot(RoomSlot room) 
    {
        if (room == null)
            return;

        if (selectedRoomSlot == room)
        {
            DeselectSelectedRoomSlot();
            return;
        }

        if (selectedCard != null)
            selectedCard.SetSelected(false);

        selectedCard = null;
        selectedRoomSlot = room;

        gameUIController?.ShowRoomTooltip(room);
        Log($"Selected {room.GetHolderName()}");
    }

    // Deselects any currently selected card or room slot and hides tooltips.
    private void DeselectCurrentSelection()
    {
        if (selectedCard != null)
            selectedCard.SetSelected(false);

        selectedCard = null;
        selectedRoomSlot = null;

        gameUIController?.HideTooltip();
    }

    // Deselects the currently selected room slot and hides tooltips.
    private void DeselectSelectedRoomSlot() 
    {
        selectedRoomSlot = null;
        gameUIController?.HideTooltip();
    }

    #endregion

    #region Draw / Hand Flow

    // Draws cards from the guest queue into the player's hand with animations and staggered timing.
    private IEnumerator DrawCardsRoutine(int amount, bool initial = false) 
    {
        if (guestCardPrefab == null || handManager == null)
            yield break;

        isBusy = true;
        RefreshSubmitButtonState();
        yield return StartCoroutine(DrawQueuedCards(amount));
        isBusy = false;
        if (initial)
            BeginInteractiveTutorials();
        RefreshSubmitButtonState();
    }

    private void BeginInteractiveTutorials()
    {
        var progress = LevelProgressManager.Instance;
        if (progress == null)
            return;
        var entries = progress.GetInteractiveTutorials(playtestTutorialPreview);
        if (entries.Count == 0)
            return;

        tutorial = gameObject.AddComponent<TutorialController>();
        tutorial.Initialize(this, progress, entries);
    }

    private IEnumerator DrawQueuedCards(int amount, bool automatic = false)
    {
        int drawsRemaining = amount;

        while (drawsRemaining > 0 && handManager.CanAutoRefill && guestQueue.Count > 0)
        {
            LevelGuestEntry guestData = guestQueue.Dequeue();
            gameUIController?.ShowWaitingCount(guestQueue.Count);
            GuestCard newCard = CreateGuestCardFromData(guestData);

            handManager.AddToHand(newCard, false);
            handManager.RefreshHandLayout();
            Canvas.ForceUpdateCanvases();
            newCard.SnapToCurrentHandPose();

            yield return StartCoroutine(cardAnimationController.AnimateDrawCardToHand(newCard));
            if (automatic)
                tutorial?.RecordArrival(newCard);

            drawsRemaining--;

            if (drawsRemaining > 0)
                yield return new WaitForSeconds(drawStaggerDelay);
        }
    }

    // Instantiates a GuestCard prefab and initializes it with data from the LevelGuestEntry.
    private GuestCard CreateGuestCardFromData(LevelGuestEntry guestData) 
    {
        string guestName = guestData.guestName;
        string cardId = $"CARD_{++nextCardId:D3}";

        RectTransform handParent = handManager.GetHandContainer() as RectTransform;
        GuestCard newCard = Instantiate(guestCardPrefab, handParent);

        newCard.Initialize(cardId, guestName, this);
        newCard.SetPreferredTraits(guestData.preferredTraits);
        newCard.SetPreferredFloorPreferences(guestData.preferredFloorPreferences);
        newCard.SetAdjacencyPreferences(guestData.adjacencyPreferences);
        newCard.SetBehaviorTraits(guestData.behaviorTraits);
        newCard.SetRequirements(guestData.requirements);

        return newCard;
    }

    // Handles returning a card from a room back to the player's hand with animation.
    private IEnumerator ReturnRoomCardToHand(RoomSlot room) 
    {
        if (room == null || !room.HasCard())
            yield break;

        isBusy = true;
        RefreshSubmitButtonState();
        GuestCard roomCard = room.CurrentCard;
        room.ClearCard();
        roomCard.SetSelected(false);

        yield return StartCoroutine(AddRoomCardBackToHand(roomCard));

        FinishInteraction();
        Log($"Returned {roomCard.DisplayName} to hand.");
    }

    // Animates a card moving back to the hand and adds it to the hand manager.
    private IEnumerator AddRoomCardBackToHand(
    GuestCard card,
    int insertionIndex = -1)
    {
        if (card == null)
            yield break;

        Transform handParent =
            handManager.GetHandContainer();

        card.transform.SetParent(handParent, true);

        if (insertionIndex < 0)
            insertionIndex = handManager.CurrentHandCount;

        // Remove the temporary drag gap without first restoring
        // the old layout.
        handManager.ClearDropPreview(false);

        handManager.AddToHandAtIndex(
            card,
            insertionIndex,
            false
        );

        Canvas.ForceUpdateCanvases();

        card.SetHandPoseLerpEnabled(false);

        yield return StartCoroutine(
            cardAnimationController.AnimateCardToHandPose(card)
        );
    }

    #endregion

    #region Card Interactions

    // Handles interactions when one card is selected and the player clicks on another card,
    // determining if they should swap or just select the new card.
    private IEnumerator HandleCardToCardInteraction(GuestCard firstCard, GuestCard secondCard) 
    {
        if (firstCard == null || secondCard == null || isBusy)
            yield break;

        isBusy = true;

        if (firstCard.CurrentLocationType == CardLocationType.Hand &&
            secondCard.CurrentLocationType == CardLocationType.Hand)
        {
            isBusy = false;
            SelectCard(secondCard);
            RefreshSubmitButtonState();
            yield break;
        }

        if (firstCard.CurrentLocationType == CardLocationType.Hand &&
            secondCard.CurrentLocationType == CardLocationType.Room &&
            secondCard.CurrentRoom != null)
        {
            string handCardName = firstCard.DisplayName;
            string roomCardName = secondCard.DisplayName;

            yield return StartCoroutine(SwapHandCardWithRoomCard(firstCard, secondCard.CurrentRoom));
            Log($"Swapped {handCardName} with {roomCardName}");

            FinishInteraction();
            yield break;
        }

        if (firstCard.CurrentLocationType == CardLocationType.Room &&
            firstCard.CurrentRoom != null &&
            secondCard.CurrentLocationType == CardLocationType.Hand)
        {
            string roomCardName = firstCard.DisplayName;
            string handCardName = secondCard.DisplayName;

            yield return StartCoroutine(SwapHandCardWithRoomCard(secondCard, firstCard.CurrentRoom));
            Log($"Swapped {handCardName} with {roomCardName}");

            FinishInteraction();
            yield break;
        }

        if (firstCard.CurrentLocationType == CardLocationType.Room &&
            secondCard.CurrentLocationType == CardLocationType.Room &&
            firstCard.CurrentRoom != null &&
            secondCard.CurrentRoom != null &&
            firstCard.CurrentRoom != secondCard.CurrentRoom)
        {
            string firstName = firstCard.DisplayName;
            string secondName = secondCard.DisplayName;

            yield return StartCoroutine(SwapRoomCards(firstCard.CurrentRoom, secondCard.CurrentRoom));
            Log($"Swapped {firstName} with {secondName}");

            FinishInteraction();
            yield break;
        }

        SelectCard(secondCard);
        isBusy = false;
        RefreshSubmitButtonState();
    }

    // Handles swapping a card from the hand with a card in a room, including animations and updating references.
    private IEnumerator SwapHandCardWithRoomCard(GuestCard handCard, RoomSlot room) 
    {
        if (handCard == null || room == null || room.CurrentCard == null || !room.CanAcceptGuest)
            yield break;

        GuestCard roomCard = room.CurrentCard;

        handManager.RemoveFromHand(handCard);
        room.ClearCard();

        handCard.SetSelected(false);
        roomCard.SetSelected(false);

        yield return StartCoroutine(cardAnimationController.AnimateCardToTarget(handCard, room.GetCardAnchor()));
        AssignCardToRoom(handCard, room);

        yield return StartCoroutine(AddRoomCardBackToHand(roomCard));
    }

    // Handles swapping two cards between two room slots, including animations and updating references.
    private IEnumerator SwapRoomCards(RoomSlot roomA, RoomSlot roomB) 
    {
        if (roomA == null || roomB == null || !roomA.HasCard() || !roomB.HasCard())
            yield break;

        GuestCard cardA = roomA.CurrentCard;
        GuestCard cardB = roomB.CurrentCard;

        roomA.ClearCard();
        roomB.ClearCard();

        cardA.SetSelected(false);
        cardB.SetSelected(false);

        yield return StartCoroutine(cardAnimationController.AnimateCardToTarget(cardA, roomB.GetCardAnchor()));
        yield return StartCoroutine(cardAnimationController.AnimateCardToTarget(cardB, roomA.GetCardAnchor()));

        AssignCardToRoom(cardB, roomA);
        AssignCardToRoom(cardA, roomB);
    }

    // Handles placing a card from the hand into an empty room or moving a card from one room to an empty room,
    // including animations and updating references.
    private IEnumerator HandleEmptyRoomInteraction(RoomSlot room) 
    {
        if (room == null || selectedCard == null || isBusy)
            yield break;

        isBusy = true;
        RefreshSubmitButtonState();

        if (selectedCard.CurrentLocationType == CardLocationType.Hand)
        {
            string cardName = selectedCard.DisplayName;
            yield return StartCoroutine(MoveHandCardToRoom(selectedCard, room));
            Log($"Placed {cardName} into {room.GetHolderName()}");
        }
        else if (selectedCard.CurrentLocationType == CardLocationType.Room && selectedCard.CurrentRoom != null)
        {
            string cardName = selectedCard.DisplayName;
            yield return StartCoroutine(MoveRoomCardToEmptyRoom(selectedCard.CurrentRoom, room));
            Log($"Moved {cardName} to {room.GetHolderName()}");
        }

        FinishInteraction();
        CheckWinState();
    }

    // Handles moving a card from the hand to an empty room, including animation and updating references.
    private IEnumerator MoveHandCardToRoom(GuestCard card, RoomSlot targetRoom) 
    {
        if (card == null || targetRoom == null || !targetRoom.CanAcceptGuest)
            yield break;

        handManager.RemoveFromHand(card);
        card.SetSelected(false);

        yield return StartCoroutine(cardAnimationController.AnimateCardToTarget(card, targetRoom.GetCardAnchor()));

        AssignCardToRoom(card, targetRoom);

        if (guestQueue.Count > 0 && handManager.CanAutoRefill && guestCardPrefab != null)
            yield return StartCoroutine(DrawQueuedCards(drawAmountPerRefill, automatic: true));
    }

    // Handles moving a card from one room to another empty room, including animation and updating references.
    private IEnumerator MoveRoomCardToEmptyRoom(RoomSlot fromRoom, RoomSlot toRoom) 
    {
        if (fromRoom == null || toRoom == null || !fromRoom.HasCard() || toRoom.HasCard() || !toRoom.CanAcceptGuest)
            yield break;

        GuestCard card = fromRoom.CurrentCard;
        fromRoom.ClearCard();

        card.SetSelected(false);

        yield return StartCoroutine(cardAnimationController.AnimateCardToTarget(card, toRoom.GetCardAnchor()));

        AssignCardToRoom(card, toRoom);
    }

    // Helper method to set the card in the room and update the card's reference to its current room.
    private void AssignCardToRoom(GuestCard card, RoomSlot room)
    {
        room.SetCard(card);
        card.SetInRoom(room);
        card.transform.SetAsLastSibling();
        card.transform.localScale = Vector3.one;
        tutorial?.RecordPlacement(card);
    }

    // Common cleanup after any card interaction, such as deselecting and refreshing UI states.
    private void FinishInteraction()
    {
        RefreshAllGuestEmotes();

        DeselectCurrentSelection();

        isBusy = false;

        RefreshSubmitButtonState();
    }

    #endregion

    #region Puzzle / Validation

    // After creating all rooms, check which ones are adjacent to elevators
    // and apply the NearElevator trait accordingly.
    private void ApplyElevatorAdjacencyTraits() 
    {
        List<RoomSlot> elevators = new List<RoomSlot>();

        for (int i = 0; i < roomSlots.Count; i++)
        {
            if (roomSlots[i].IsElevator)
                elevators.Add(roomSlots[i]);
        }

        for (int i = 0; i < roomSlots.Count; i++)
        {
            RoomSlot slot = roomSlots[i];

            if (slot.IsElevator)
                continue;

            bool nearElevator = false;

            for (int e = 0; e < elevators.Count; e++)
            {
                if (!elevators[e].IsBrokenElevator &&
    slot.IsAdjacentTo(elevators[e]))
                {
                    nearElevator = true;
                    break;
                }
            }

            if (nearElevator)
                slot.AddTrait(RoomTrait.NearElevator);
            else
                slot.RemoveTrait(RoomTrait.NearElevator);
        }
    }

    // Checks if all guests that are currently placed in rooms are in their perfect match rooms,
    // and returns false if any guest is incorrectly placed. Also returns false if no guests are placed.
    public bool AreAllPlacedGuestsCorrect() 
    {
        bool hasAnyPlacedGuest = false;

        for (int i = 0; i < roomSlots.Count; i++)
        {
            RoomSlot room = roomSlots[i];

            if (!room.HasCard())
                continue;

            hasAnyPlacedGuest = true;

            GuestCard guest = room.CurrentCard;
            if (guest == null || !guest.IsPerfectMatch(room))
                return false;
        }

        return hasAnyPlacedGuest;
    }

    // Helper method to check if a specific room has a guest
    // and if that guest is a perfect match for the room.
    public bool IsRoomCorrect(RoomSlot room) 
    {
        if (room == null || !room.HasCard() || room.CurrentCard == null)
            return false;

        return room.CurrentCard.IsPerfectMatch(room);
    }

    // Checks if all placed guests are correct and logs the current progress.
    // If all guests are correctly placed, it logs a win message.
    private void CheckWinState()
    {
        Log($"Satisfied guests: {CountCorrectlyAssignedGuests()} / {levelConfig.guests.Count}");
    }

    // Counts how many guests are currently placed in rooms that are a perfect match for them.
    public int CountCorrectlyAssignedGuests() 
    {
        int correct = 0;

        for (int i = 0; i < roomSlots.Count; i++)
        {
            RoomSlot room = roomSlots[i];

            if (room.HasCard() && room.CurrentCard != null && room.CurrentCard.IsPerfectMatch(room))
                correct++;
        }

        return correct;
    }

    // Counts how many room slots can accept guests (i.e. are not elevators).
    private int GetGuestRoomSlotCount() 
    {
        int count = 0;

        for (int i = 0; i < roomSlots.Count; i++)
        {
            if (roomSlots[i].CanAcceptGuest)
                count++;
        }

        return count;
    }

    public List<RoomSlot> GetNoiseAdjacentRooms(RoomSlot room)
    {
        List<RoomSlot> adjacentRooms = new();

        if (room == null)
            return adjacentRooms;

        for (int i = 0; i < roomSlots.Count; i++)
        {
            RoomSlot other = roomSlots[i];

            if (other == null || other == room)
                continue;

            if (room.IsNoiseAdjacentTo(other))
                adjacentRooms.Add(other);
        }

        return adjacentRooms;
    }

    public bool AreAllGuestsAssigned()
    {
        int placedGuests = 0;

        for (int i = 0; i < roomSlots.Count; i++)
        {
            RoomSlot room = roomSlots[i];

            if (room.CanAcceptGuest && room.HasCard())
                placedGuests++;
        }

        return placedGuests >= levelConfig.guests.Count;
    }

    private void RefreshAllGuestEmotes()
    {
        for (int i = 0; i < roomSlots.Count; i++)
        {
            RoomSlot room = roomSlots[i];

            if (!room.HasCard() || room.CurrentCard == null)
                continue;

            room.CurrentCard.RefreshSatisfactionEmote();
        }
    }

    #endregion

    #region UI Helpers


    // Logs a message to the GameUIController if it exists, otherwise logs to the console.
    private void Log(string message) 
    {
        if (gameUIController != null)
            gameUIController.SetDebugMessage(message);
        else
            Debug.Log(message);
    }

    public List<RoomSlot> GetAdjacentRooms(RoomSlot room)
    {
        List<RoomSlot> adjacentRooms = new();

        if (room == null)
            return adjacentRooms;

        for (int i = 0; i < roomSlots.Count; i++)
        {
            RoomSlot other = roomSlots[i];

            if (other == null || other == room)
                continue;

            if (room.IsAdjacentTo(other))
                adjacentRooms.Add(other);
        }

        return adjacentRooms;
    }

    private bool CanSubmit => CanInteract && (tutorial == null || tutorial.CanSubmit);

    public void OnSubmitButtonPressed()
    {
        if (!CanSubmit)
            return;

        if (!AreAllGuestsAssigned())
        {
            Log("Assign every guest before submitting.");
            return;
        }

        levelSubmitted = true;
        SetResultEmotesHidden(true);
        tutorial?.RecordSubmission();
        DeselectCurrentSelection();
        RefreshSubmitButtonState();

        int satisfiedGuests = CountCorrectlyAssignedGuests();
        int totalGuests = levelConfig.guests.Count;
        int stars = CalculateStarRating(satisfiedGuests, totalGuests);

        Log($"Level complete! Hotel Rating: {stars} Stars ({satisfiedGuests}/{totalGuests} guests satisfied)");

        LevelProgressManager.Instance?.CompleteCurrentLevel(stars);
        gameUIController?.ShowLevelCompletePanel(stars, satisfiedGuests, totalGuests, KeepArranging);
    }

    // Emotes use independent sorting canvases. Temporarily mask their artwork
    // without changing the guest mood or restarting any timers.
    private void SetResultEmotesHidden(bool hidden)
    {
        foreach (var room in roomSlots)
            if (room.CurrentCard != null)
            {
                var emote = room.CurrentCard.GetComponentInChildren<GuestEmoteUI>(true);
                if (emote == null)
                    continue;
                if (!emote.TryGetComponent(out CanvasGroup visibility))
                    visibility = emote.gameObject.AddComponent<CanvasGroup>();
                visibility.alpha = hidden ? 0f : 1f;
            }
    }

    private void KeepArranging()
    {
        if (!levelSubmitted)
            return;
        gameUIController.HideLevelCompletePanel();
        SetResultEmotesHidden(false);
        levelSubmitted = false;
        RefreshSubmitButtonState();
    }

    private int CalculateStarRating(int satisfiedGuests, int totalGuests)
    {
        if (totalGuests <= 0)
            return 1;

        float percent = satisfiedGuests / (float)totalGuests;

        if (percent >= 1f) return 5;
        if (percent >= 0.8f) return 4;
        if (percent >= 0.6f) return 3;
        if (percent >= 0.4f) return 2;

        return 1;
    }

    private void RefreshSubmitButtonState()
    {
        bool canSubmit = CanSubmit && levelConfig != null && AreAllGuestsAssigned();
        gameUIController?.SetSubmitButtonState(canSubmit);
    }

    internal bool TryBeginCardDrag(GuestCard card)
    {
        if (!CanInteract || !OwnsCard(card))
            return false;

        gameUIController?.HideTooltip();
        draggingCard = card;
        RefreshSubmitButtonState();
        return true;
    }

    internal bool ReleaseCardDrag(GuestCard card)
    {
        if (draggingCard != card)
            return false;

        draggingCard = null;
        RefreshSubmitButtonState();
        return true;
    }

    private bool OwnsCard(GuestCard card) =>
        card != null && (handManager.Contains(card) ||
            (card.CurrentRoom != null && card.CurrentRoom.CurrentCard == card));

    internal bool IsValidCardDrop(GuestCard card, RoomSlot room, bool droppedOnHand)
    {
        if (droppedOnHand)
            return true;

        return room != null && room.CanAcceptGuest && room != card.CurrentRoom && roomSlots.Contains(room);
    }

    public void OnGuestCardDropped(
    GuestCard card,
    RoomSlot targetRoom,
    bool droppedOnHand,
    int handDropIndex)
    {
        if (!CanInteract || !OwnsCard(card))
            return;

        StartCoroutine(
            HandleCardDroppedRoutine(
                card,
                targetRoom,
                droppedOnHand,
                handDropIndex
            )
        );
    }

    private IEnumerator HandleCardDroppedRoutine(
    GuestCard card,
    RoomSlot targetRoom,
    bool droppedOnHand,
    int handDropIndex)
    {
        isBusy = true;
        RefreshSubmitButtonState();

        // The card was dropped over the hand area.
        if (droppedOnHand)
        {
            if (card.CurrentLocationType == CardLocationType.Room &&
                card.CurrentRoom != null)
            {
                RoomSlot previousRoom = card.CurrentRoom;
                previousRoom.ClearCard();

                card.SetSelected(false);

                yield return StartCoroutine(
                    AddRoomCardBackToHand(
                        card,
                        handDropIndex
                    )
                );

                RefreshAllGuestEmotes();
                DeselectCurrentSelection();

                isBusy = false;
                RefreshSubmitButtonState();
                CheckWinState();
                yield break;
            }

            if (card.CurrentLocationType == CardLocationType.Hand)
            {
                yield return StartCoroutine(
                    ReorderCardInHand(
                        card,
                        handDropIndex
                    )
                );

                isBusy = false;
                RefreshSubmitButtonState();
                yield break;
            }
        }

        // Dropped somewhere that is neither the hand nor a usable room.
        if (!IsValidCardDrop(card, targetRoom, droppedOnHand))
        {
            yield return StartCoroutine(
                ReturnDraggedCardToCurrentLocation(card)
            );

            isBusy = false;
            RefreshSubmitButtonState();
            yield break;
        }

        if (card.CurrentLocationType == CardLocationType.Hand)
        {
            if (!targetRoom.HasCard())
            {
                yield return StartCoroutine(
                    MoveHandCardToRoom(card, targetRoom)
                );
            }
            else
            {
                yield return StartCoroutine(
                    SwapHandCardWithRoomCard(card, targetRoom)
                );
            }
        }
        else if (card.CurrentLocationType == CardLocationType.Room &&
                 card.CurrentRoom != null)
        {
            RoomSlot fromRoom = card.CurrentRoom;

            if (fromRoom == targetRoom)
            {
                yield return StartCoroutine(
                    ReturnDraggedCardToCurrentLocation(card)
                );
            }
            else if (!targetRoom.HasCard())
            {
                yield return StartCoroutine(
                    MoveRoomCardToEmptyRoom(fromRoom, targetRoom)
                );
            }
            else
            {
                yield return StartCoroutine(
                    SwapRoomCards(fromRoom, targetRoom)
                );
            }
        }

        FinishInteraction();
        CheckWinState();
    }

    private IEnumerator ReturnDraggedCardToCurrentLocation(GuestCard card)
    {
        if (card == null)
            yield break;

        if (card.CurrentLocationType == CardLocationType.Hand)
        {
            Transform handParent = handManager.GetHandContainer();
            card.transform.SetParent(handParent, false);
            card.transform.localScale = Vector3.one;

            handManager.RefreshHandLayout();
            Canvas.ForceUpdateCanvases();

            yield return StartCoroutine(cardAnimationController.AnimateCardToHandPose(card));
        }
        else if (card.CurrentLocationType == CardLocationType.Room && card.CurrentRoom != null)
        {
            yield return StartCoroutine(cardAnimationController.AnimateCardToTarget(
                card,
                card.CurrentRoom.GetCardAnchor()
            ));

            card.SetInRoom(card.CurrentRoom);
        }

        card.SetHandPoseLerpEnabled(true);
        card.RestoreDragOrigin();
    }

    private IEnumerator ReorderCardInHand(
    GuestCard card,
    int insertionIndex)
    {
        if (card == null)
            yield break;

        Transform handParent =
            handManager.GetHandContainer();

        // Keep the card's current screen position when moving it
        // back under the hand container.
        card.transform.SetParent(handParent, true);
        card.transform.localScale = Vector3.one;

        // Change the list order and assign all new hand poses.
        handManager.MoveCardToIndex(
            card,
            insertionIndex
        );

        Canvas.ForceUpdateCanvases();

        // Let GuestCard.Update smoothly move the dragged card
        // and every neighboring card to the new layout.
        card.SetHandPoseLerpEnabled(true);

        yield return null;
    }

    public void OnRetryButtonPressed()
    {
        LevelProgressManager.Instance?.RetryCurrentLevel();
    }

    public void OnContinueButtonPressed()
    {
        LevelProgressManager.Instance?.ContinueToNextLevel();
    }


    public void LoadLevel(LevelConfig config)
    {
        tutorial?.Cancel();
        if (tutorial != null)
            Destroy(tutorial);
        tutorial = null;
        levelConfig = config;
        gameStarted = false;

        draggingCard?.OnCancel(null);
        levelSubmitted = false;
        isBusy = false;

        gameUIController?.HideLevelCompletePanel();

        InitializeRooms();
        StartGame();
    }

    private void RetryTestLevel()
    {
        // Reload the current scene.
        // The existing test puzzle will be regenerated
        // unless we preserve its seed.
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    #endregion
}