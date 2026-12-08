using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// GuestCard represents one guest card in the game.
// It handles:
// - the guest's name
// - the guest's preferred room traits
// - the guest's preferred floor
// - click behavior
// - hover/selected visuals
// - hand fan positioning
// - checking if the guest matches a room
public class GuestCard : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    IPointerClickHandler,
    IBeginDragHandler,
    IDragHandler,
    IEndDragHandler,
    ICancelHandler
{
    [Header("UI")]

    // Text that displays the guest's name.
    [SerializeField] private TMP_Text nameText;

    // Button reference. Not heavily used here, but useful for UI behavior later.
    [SerializeField] private Button button;

    // List of basic requirements for this guest, such as needing a bed or a non-smoking room.
    [SerializeField] private List<GuestRequirement> requirements = new();

    public IReadOnlyList<GuestRequirement> Requirements => requirements;

    // List of adjacency preferences for this guest, such as hating a smoking neighbor or wanting a specific guest next door
    [SerializeField] private List<GuestAdjacencyPreference> adjacencyPreferences = new();
    public IReadOnlyList<GuestAdjacencyPreference> AdjacencyPreferences => adjacencyPreferences;

    // Room traits this guest wants.
    // Example: Balcony, Scenic, NonSmoking.
    [SerializeField] private List<RoomTrait> preferredTraits = new List<RoomTrait>();

    // Public read-only access to this guest's preferred traits.
    public IReadOnlyList<RoomTrait> PreferredTraits => preferredTraits;

    [SerializeField] private List<GuestBehaviorTrait> behaviorTraits = new();
    public IReadOnlyList<GuestBehaviorTrait> BehaviorTraits => behaviorTraits;

    // Floor preferences this guest has.
    // Example: FirstFloor, SecondFloor, ThirdFloor.
    [SerializeField] private List<FloorPreference> preferredFloorPreferences = new List<FloorPreference>();

    // Public read-only access to this guest's floor preferences.
    public IReadOnlyList<FloorPreference> PreferredFloorPreferences => preferredFloorPreferences;

    [Header("Main Guest Icons")]
    [SerializeField] private Transform guestIconContainer;
    [SerializeField] private GameObject guestIconPrefab;
    [SerializeField] private int maxGuestIcons = 4;

    [SerializeField] private RoomTraitIconDatabase traitIconDatabase;
    [SerializeField] private GuestBehaviorIconDatabase behaviorIconDatabase;
    [SerializeField] private GuestRequirementIconDatabase requirementIconDatabase;
    [SerializeField] private GuestAdjacencyPreferenceIconDatabase adjacencyIconDatabase;

    [Header("Floor Preference Icons")]

    // Database that converts FloorPreference values into sprites/icons.
    [SerializeField] private FloorPreferenceIconDatabase floorPreferenceIconDatabase;

    // Parent object where floor preference icons are spawned.
    [SerializeField] private Transform floorPreferenceIconContainer;

    // Prefab used for each floor preference icon.
    [SerializeField] private GameObject floorPreferenceIconPrefab;

    [Header("Selection Visual")]

    // The visual part of the card.
    // This can be different from the root so the card can move in the hand
    // while only the artwork pops upward on hover/selection.
    [SerializeField] private RectTransform visualRoot;

    // How high the card rises when selected.
    [SerializeField] private float selectedRise = 25f;

    // How much the card grows when selected.
    [SerializeField] private float selectedScale = 1.08f;

    // How quickly the visual hover/selection animation happens.
    [SerializeField] private float visualLerpSpeed = 12f;

    [Header("Satisfaction Emote")]
    [SerializeField] private GuestEmoteUI emoteUI;

    [Header("Hand Dragging")]
    [SerializeField] private HandDropZone handDropZone;

    [Header("Hover Visual")]

    // How high the card rises when hovered.
    [SerializeField] private float hoverRise = 10f;

    // How much the card grows when hovered.
    [SerializeField] private float hoverScale = 1.02f;

    [Header("Hand Fan")]

    // How fast the card moves toward its target hand position.
    [SerializeField] private float handPoseLerpSpeed = 14f;

    // If true, the card smoothly moves toward its hand pose.
    // If false, another script can move the card manually during animations.
    private bool handPoseLerpEnabled = true;

    // Unique ID for this card.
    // Example: CARD_001.
    public string CardId { get; private set; }

    // The guest's visible name.
    public string DisplayName { get; private set; }

    // Where the card currently is:
    // Deck, Hand, or Room.
    public CardLocationType CurrentLocationType { get; private set; } = CardLocationType.Deck;

    // If the card is in a room, this stores which room.
    public RoomSlot CurrentRoom { get; private set; }

    // Reference to the GameManager.
    // This lets the card tell the GameManager when it was clicked.
    private GameManager gameManager;

    // Whether this card is currently selected.
    private bool isSelected;

    // Whether the mouse is hovering this card.
    private bool isHovered;

    // The visual RectTransform of the card art.
    private RectTransform visualRect;

    // The root RectTransform of the whole card.
    private RectTransform rootRect;

    // Target visual offset for hover/selection movement.
    private Vector2 targetVisualOffset;

    // Target visual scale for hover/selection growth.
    private Vector3 targetVisualScale = Vector3.one;

    // Target position for this card in the hand fan.
    private Vector2 targetHandAnchoredPos;

    // Target rotation for this card in the hand fan.
    private float targetHandRotationZ;

  

    private Canvas rootCanvas;
    private CanvasGroup canvasGroup;
    private Transform dragOriginalParent;
    private Vector3 dragOriginalPosition;
    private Quaternion dragOriginalRotation;
    private Vector3 dragOriginalScale;
    private int dragOriginalSibling;
    private int dragPointerId;
    private bool dragOriginalRaycasts;
    private bool dragOriginalSelection;
    private bool dragOriginalHover;
    private bool dragOriginalLerp;
    private bool isDragging;
    private bool hasDragOrigin;

    private void Awake()
    {
        // Cache this card's root RectTransform.
        rootRect = transform as RectTransform;

        // If a visualRoot was assigned, use it.
        // Otherwise, use the whole card as the visual.
        visualRect = visualRoot != null ? visualRoot : rootRect;

        // Set default target values.
        targetVisualOffset = Vector2.zero;
        targetVisualScale = Vector3.one;
        targetHandAnchoredPos = Vector2.zero;
        targetHandRotationZ = 0f;

        rootCanvas = GetComponentInParent<Canvas>();
        canvasGroup = GetComponent<CanvasGroup>();

        if (canvasGroup == null)
            canvasGroup = gameObject.AddComponent<CanvasGroup>();

        if(handDropZone == null)
    handDropZone = FindFirstObjectByType<HandDropZone>();
    }

    private void Update()
    {
        // Smoothly move and rotate the card toward its hand position.
        // This is what creates the fan layout movement.
        if (rootRect != null && handPoseLerpEnabled)
        {
            rootRect.anchoredPosition = Vector2.Lerp(
                rootRect.anchoredPosition,
                targetHandAnchoredPos,
                Time.deltaTime * handPoseLerpSpeed
            );

            Quaternion targetRot = Quaternion.Euler(0f, 0f, targetHandRotationZ);

            rootRect.localRotation = Quaternion.Lerp(
                rootRect.localRotation,
                targetRot,
                Time.deltaTime * handPoseLerpSpeed
            );
        }

        // Smoothly move and scale the visual part of the card.
        // This handles hover and selected effects.
        if (visualRect != null)
        {
            visualRect.anchoredPosition = Vector2.Lerp(
                visualRect.anchoredPosition,
                targetVisualOffset,
                Time.deltaTime * visualLerpSpeed
            );

            visualRect.localScale = Vector3.Lerp(
                visualRect.localScale,
                targetVisualScale,
                Time.deltaTime * visualLerpSpeed
            );
        }
    }

    // Called when the card is first created.
    // GameManager passes in the ID, name, and itself.
    public void Initialize(string cardId, string displayName, GameManager manager)
    {
        CardId = cardId;
        DisplayName = displayName;
        gameManager = manager;

        // Show the guest name on the card.
        if (nameText != null)
            nameText.text = displayName;

        isSelected = false;
        isHovered = false;


        if (emoteUI != null)
            emoteUI.Hide();

        // Reset visuals and create icons.
        RefreshVisualTargets(true);
        SetHandPose(Vector2.zero, 0f, true);
        RefreshMainGuestIcons();
        RefreshFloorPreferenceIcons();
    }

    // Sets whether this card is selected.
    public void SetSelected(bool selected, bool instant = false)
    {
        isSelected = selected;
        RefreshVisualTargets(instant);
    }

    // Sets where this card should sit in the hand fan.
    public void SetHandPose(Vector2 anchoredPos, float rotationZ, bool instant = false)
    {
        targetHandAnchoredPos = anchoredPos;
        targetHandRotationZ = rotationZ;

        // If instant is true, immediately move there instead of lerping.
        if (instant && rootRect != null)
        {
            rootRect.anchoredPosition = targetHandAnchoredPos;
            rootRect.localRotation = Quaternion.Euler(0f, 0f, targetHandRotationZ);
        }
    }

    public bool IsSelected()
    {
        return isSelected;
    }

    // Fully resets the card's visual state immediately.
    public void ResetVisualInstant()
    {
        if (rootRect != null)
        {
            rootRect.anchoredPosition = Vector2.zero;
            rootRect.localRotation = Quaternion.identity;
        }

        if (visualRect != null)
        {
            visualRect.anchoredPosition = Vector2.zero;
            visualRect.localScale = Vector3.one;
        }

        targetHandAnchoredPos = Vector2.zero;
        targetHandRotationZ = 0f;
        targetVisualOffset = Vector2.zero;
        targetVisualScale = Vector3.one;
        isSelected = false;
        isHovered = false;
    }

    // Marks this card as being in the player's hand.
    public void SetInHand()
    {
        CurrentLocationType = CardLocationType.Hand;
        CurrentRoom = null;

        if (emoteUI != null)
            emoteUI.Hide();
    }

    // Marks this card as being inside a room.
    public void SetInRoom(RoomSlot room)
    {
        CurrentLocationType = CardLocationType.Room;
        CurrentRoom = room;

        isHovered = false;
        isSelected = false;

        ClearHandPoseInstant();
        RefreshVisualTargets(true);

        transform.localScale = Vector3.one;
    }

    // Called when the mouse enters the card.
    public void OnPointerEnter(PointerEventData eventData)
    {
        // Only cards in the hand get hover effects.
        if (CurrentLocationType != CardLocationType.Hand)
            return;

        isHovered = true;
        RefreshVisualTargets(false);
    }

    // Called when the mouse leaves the card.
    public void OnPointerExit(PointerEventData eventData)
    {
        isHovered = false;
        RefreshVisualTargets(false);
    }

    // Recalculates how high and large the card should visually be.
    private void RefreshVisualTargets(bool instant)
    {
        float rise = 0f;
        float scale = 1f;

        // Hover makes the card rise a little.
        if (isHovered)
        {
            rise += hoverRise;
            scale *= hoverScale;
        }

        // Selection makes the card rise more and grow more.
        if (isSelected)
        {
            rise += selectedRise;
            scale *= selectedScale;
        }

        targetVisualOffset = new Vector2(0f, rise);
        targetVisualScale = Vector3.one * scale;

        // Apply instantly if requested.
        if (instant && visualRect != null)
        {
            visualRect.anchoredPosition = targetVisualOffset;
            visualRect.localScale = targetVisualScale;
        }
    }

    // Called automatically when the player clicks this card.
    public void OnPointerClick(PointerEventData eventData)
    {
        if (gameManager == null || eventData == null)
            return;

        // Left click selects, places, swaps, etc.
        // The GameManager decides what actually happens.
        if (eventData.button == PointerEventData.InputButton.Left)
        {
            gameManager.OnGuestCardLeftClicked(this);
        }
        // Right click usually returns the card from a room to the hand.
        else if (eventData.button == PointerEventData.InputButton.Right)
        {
            gameManager.OnGuestCardRightClicked(this);
        }
    }

    // Resets this card's hand fan position/rotation instantly.
    public void ClearHandPoseInstant()
    {
        targetHandAnchoredPos = Vector2.zero;
        targetHandRotationZ = 0f;

        if (rootRect != null)
        {
            rootRect.anchoredPosition = Vector2.zero;
            rootRect.localRotation = Quaternion.identity;
        }
    }

    // Counts how many of this guest's preferred traits the room has.
    // Example:
    // Guest wants Scenic and Balcony.
    // Room has Scenic only.
    // Result = 1.
    public int CountMatchedTraits(RoomSlot room)
    {
        if (room == null)
            return 0;

        int matches = 0;

        for (int i = 0; i < preferredTraits.Count; i++)
        {
            if (room.HasTrait(preferredTraits[i]))
                matches++;
        }

        return matches;
    }

    // Checks whether this room fully satisfies this guest.
    public bool IsPerfectMatch(RoomSlot room)
    {
        if (room == null)
            return false;

        int topFloor = gameManager != null ? gameManager.GetTopFloorIndex() : 1;
        return PuzzleRules.RoomMatchesGuest(room.Traits, room.FloorIndex, preferredTraits,
            preferredFloorPreferences, requirements, topFloor) && MatchesAdjacencyPreferences(room);
    }

    // Replaces this guest's preferred room traits.
    public void SetPreferredTraits(List<RoomTrait> newTraits)
    {
        preferredTraits.Clear();

        if (newTraits != null)
            preferredTraits.AddRange(newTraits);

        RefreshMainGuestIcons();
    }

    // Replaces this guest's preferred floor preferences.
    public void SetPreferredFloorPreferences(List<FloorPreference> newPreferences)
    {
        preferredFloorPreferences.Clear();

        if (newPreferences != null)
            preferredFloorPreferences.AddRange(newPreferences);

        RefreshFloorPreferenceIcons();
    }

    private void RefreshMainGuestIcons()
    {
        if (guestIconContainer == null || guestIconPrefab == null)
            return;

        for (int i = guestIconContainer.childCount - 1; i >= 0; i--)
            Destroy(guestIconContainer.GetChild(i).gameObject);

        int added = 0;

        for (int i = 0; i < preferredTraits.Count && added < maxGuestIcons; i++)
        {
            AddGuestIcon(traitIconDatabase.GetIcon(preferredTraits[i]));
            added++;
        }

        for (int i = 0; i < behaviorTraits.Count && added < maxGuestIcons; i++)
        {
            AddGuestIcon(behaviorIconDatabase.GetIcon(behaviorTraits[i]));
            added++;
        }

        for (int i = 0; i < requirements.Count && added < maxGuestIcons; i++)
        {
            AddGuestIcon(requirementIconDatabase.GetIcon(requirements[i]));
            added++;
        }

        for (int i = 0; i < adjacencyPreferences.Count && added < maxGuestIcons; i++)
        {
            AddGuestIcon(adjacencyIconDatabase.GetIcon(adjacencyPreferences[i].type));
            added++;
        }
    }

    private void AddGuestIcon(Sprite sprite)
    {
        GameObject iconObj = Instantiate(guestIconPrefab, guestIconContainer);

        TraitIconUI iconUI = iconObj.GetComponent<TraitIconUI>();
        if (iconUI != null)
            iconUI.SetSprite(sprite);
    }

    // Instantly moves the card to its current target hand position.
    // Useful after layout changes so cards don't visually jump.
    public void SnapToCurrentHandPose()
    {
        if (rootRect != null)
        {
            rootRect.anchoredPosition = targetHandAnchoredPos;
            rootRect.localRotation = Quaternion.Euler(0f, 0f, targetHandRotationZ);
        }

        if (visualRect != null)
        {
            visualRect.anchoredPosition = targetVisualOffset;
            visualRect.localScale = targetVisualScale;
        }
    }

    // Returns the target hand position.
    // CardAnimationController uses this during draw animations.
    public Vector2 GetTargetHandAnchoredPos()
    {
        return targetHandAnchoredPos;
    }

    // Returns the target hand rotation.
    // CardAnimationController uses this during draw animations.
    public float GetTargetHandRotationZ()
    {
        return targetHandRotationZ;
    }

    // Instantly sets the card root position and rotation.
    // Used by animation scripts that want direct control.
    public void SetRootPoseInstant(Vector2 anchoredPos, float rotationZ)
    {
        if (rootRect != null)
        {
            rootRect.anchoredPosition = anchoredPos;
            rootRect.localRotation = Quaternion.Euler(0f, 0f, rotationZ);
        }
    }

    // Turns automatic hand pose smoothing on or off.
    // During special animations, this is turned off so the animation script can move the card.
    public void SetHandPoseLerpEnabled(bool enabled)
    {
        handPoseLerpEnabled = enabled;
    }

    // Sets this guest's adjacency preferences.
    public void SetAdjacencyPreferences(List<GuestAdjacencyPreference> newPreferences)
    {
        adjacencyPreferences.Clear();

        if (newPreferences != null)
            adjacencyPreferences.AddRange(newPreferences);

        RefreshMainGuestIcons();
    }

    private bool MatchesAdjacencyPreferences(RoomSlot room)
    {
        if (gameManager == null || adjacencyPreferences.Count == 0)
            return true;

        List<RoomSlot> neighbors = gameManager.GetNoiseAdjacentRooms(room);
        foreach (GuestAdjacencyPreference preference in adjacencyPreferences)
        {
            bool needsNamedNeighbor = preference.type == GuestAdjacencyPreferenceType.WantsNamedGuestNeighbor;
            bool foundNamedNeighbor = false;
            foreach (RoomSlot neighbor in neighbors)
            {
                GuestCard card = neighbor.CurrentCard;
                if (card == null)
                    continue;

                if (needsNamedNeighbor)
                {
                    if (room.IsAdjacentTo(neighbor) && PuzzleRules.MatchesNeighborName(preference.targetGuestName, card.DisplayName))
                    {
                        foundNamedNeighbor = true;
                        break;
                    }
                }
                else if (PuzzleRules.IsConflictAdjacent(PuzzleRules.GetNeighborConflict(preference.type, card.behaviorTraits),
                    room.FloorIndex, room.ColumnIndex, neighbor.FloorIndex, neighbor.ColumnIndex))
                    return false;
            }

            if (needsNamedNeighbor && !foundNamedNeighbor)
                return false;
        }

        return true;
    }

    public void SetBehaviorTraits(List<GuestBehaviorTrait> newTraits)
    {
        behaviorTraits.Clear();

        if (newTraits != null)
            behaviorTraits.AddRange(newTraits);

        RefreshMainGuestIcons();
    }

    public void SetRequirements(List<GuestRequirement> newRequirements)
    {
        requirements.Clear();

        if (newRequirements != null)
            requirements.AddRange(newRequirements);

        RefreshMainGuestIcons();
    }

    public bool HasBehaviorTrait(GuestBehaviorTrait trait)
    {
        return behaviorTraits.Contains(trait);
    }

    // Rebuilds the floor preference icons on the guest card.
    private void RefreshFloorPreferenceIcons()
    {
        if (floorPreferenceIconContainer == null || floorPreferenceIconPrefab == null || floorPreferenceIconDatabase == null)
            return;

        // Clear old icons first.
        for (int i = floorPreferenceIconContainer.childCount - 1; i >= 0; i--)
        {
            Destroy(floorPreferenceIconContainer.GetChild(i).gameObject);
        }

        // Spawn one icon for each floor preference.
        for (int i = 0; i < preferredFloorPreferences.Count; i++)
        {

            FloorPreference preference = preferredFloorPreferences[i];
            GameObject iconObj = Instantiate(floorPreferenceIconPrefab, floorPreferenceIconContainer);

            Sprite iconSprite = floorPreferenceIconDatabase.GetIcon(preference);

            TraitIconUI iconUI = iconObj.GetComponent<TraitIconUI>();
            if (iconUI != null)
            {
                iconUI.SetSprite(iconSprite);
            }
            else
            {
                Image image = iconObj.GetComponent<Image>();
                if (image != null)
                {
                    image.sprite = iconSprite;
                    image.enabled = iconSprite != null;
                }
            }
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (eventData == null || eventData.button != PointerEventData.InputButton.Left ||
            gameManager == null || !gameManager.TryBeginCardDrag(this))
            return;

        isDragging = true;
        hasDragOrigin = true;
        dragPointerId = eventData.pointerId;
        dragOriginalParent = transform.parent;
        dragOriginalPosition = transform.localPosition;
        dragOriginalRotation = transform.localRotation;
        dragOriginalScale = transform.localScale;
        dragOriginalSibling = transform.GetSiblingIndex();
        dragOriginalRaycasts = canvasGroup == null || canvasGroup.blocksRaycasts;
        dragOriginalSelection = isSelected;
        dragOriginalHover = isHovered;
        dragOriginalLerp = handPoseLerpEnabled;

        isHovered = false;
        isSelected = false;
        RefreshVisualTargets(true);

        SetHandPoseLerpEnabled(false);

        if (canvasGroup != null)
            canvasGroup.blocksRaycasts = false;

        if (rootCanvas == null)
            rootCanvas = GetComponentInParent<Canvas>();

        if (rootCanvas != null)
            transform.SetParent(rootCanvas.transform, true);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!isDragging || eventData == null || eventData.pointerId != dragPointerId || rootRect == null)
            return;

        rootRect.position = eventData.position;

        if (handDropZone == null)
            return;

        bool isInsideHand = handDropZone.ContainsScreenPoint(
            eventData.position,
            eventData.pressEventCamera
        );

        if (isInsideHand)
        {
            handDropZone.PreviewDrop(
                eventData.position,
                eventData.pressEventCamera,
                this
            );
        }
        else
        {
            handDropZone.ClearPreview();
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (!isDragging || eventData == null || eventData.pointerId != dragPointerId)
            return;

        isDragging = false;
        if (canvasGroup != null)
            canvasGroup.blocksRaycasts = dragOriginalRaycasts;

        RoomSlot targetRoom = null;
        bool droppedOnHand = false;
        int handDropIndex = -1;

        if (handDropZone != null)
        {
            droppedOnHand = handDropZone.ContainsScreenPoint(
                eventData.position,
                eventData.pressEventCamera
            );

            if (droppedOnHand)
            {
                handDropIndex = handDropZone.GetDropIndex(
                    eventData.position,
                    eventData.pressEventCamera,
                    this
                );
            }
            else
            {
                handDropZone.ClearPreview();
            }
        }

        if (!droppedOnHand)
        {
            GameObject hitObject =
                eventData.pointerCurrentRaycast.gameObject;

            if (hitObject != null)
            {
                targetRoom =
                    hitObject.GetComponentInParent<RoomSlot>();
            }
        }

        if (gameManager == null || !gameManager.ReleaseCardDrag(this))
        {
            RestoreDragOrigin();
            return;
        }

        if (gameManager.IsValidCardDrop(this, targetRoom, droppedOnHand))
            hasDragOrigin = false;

        gameManager.OnGuestCardDropped(this, targetRoom, droppedOnHand, handDropIndex);
    }

    public void OnCancel(BaseEventData eventData)
    {
        if (!isDragging)
            return;

        isDragging = false;
        if (gameManager != null)
            gameManager.ReleaseCardDrag(this);
        RestoreDragOrigin();
    }

    private void OnDisable() => OnCancel(null);

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
            OnCancel(null);
    }

    internal void RestoreDragOrigin()
    {
        if (!hasDragOrigin)
            return;

        hasDragOrigin = false;
        if (handDropZone != null)
            handDropZone.ClearPreview();

        if (dragOriginalParent != null)
        {
            transform.SetParent(dragOriginalParent, false);
            transform.SetSiblingIndex(dragOriginalSibling);
            transform.localPosition = dragOriginalPosition;
            transform.localRotation = dragOriginalRotation;
            transform.localScale = dragOriginalScale;
        }

        if (canvasGroup != null)
            canvasGroup.blocksRaycasts = dragOriginalRaycasts;

        isSelected = dragOriginalSelection;
        isHovered = dragOriginalHover;
        SetHandPoseLerpEnabled(dragOriginalLerp);
        RefreshVisualTargets(true);
    }

    public void RefreshSatisfactionEmote()
    {
        if (emoteUI == null)
            return;

        if (CurrentLocationType != CardLocationType.Room || CurrentRoom == null)
        {
            emoteUI.Hide();
            return;
        }

        if (IsPerfectMatch(CurrentRoom))
            emoteUI.ShowHappy();
        else
            emoteUI.ShowUnhappy();
    }
}