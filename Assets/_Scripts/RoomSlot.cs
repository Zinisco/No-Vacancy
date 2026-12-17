using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// RoomSlot represents one space on the hotel board.
// This could be a normal guest room or an elevator slot.
public class RoomSlot : MonoBehaviour,
    IPointerClickHandler,
    IPointerEnterHandler,
    IPointerExitHandler,
    IBeginDragHandler,
    IDragHandler,
    IEndDragHandler
{
    [Header("Slot Data")]

    // The visible room number, like "101", "102", etc.
    [SerializeField] private string roomNumber = "101";

    // Tells us whether this slot is a Room or an Elevator.
    [SerializeField] private SlotType slotType = SlotType.Room;

    // Which floor this room is on.
    // Example: 1 = first floor, 2 = second floor.
    [SerializeField] private int floorIndex;

    // Which horizontal position this room is in on its floor.
    // This is used for adjacency checks.
    [SerializeField] private int columnIndex;

    // The traits this room has.
    // Example: Smoking, Balcony, Scenic, Budget.
    [SerializeField] private List<RoomTrait> traits = new List<RoomTrait>();

    // Public read-only access to the room traits.
    // Other scripts can look at the traits, but they cannot directly change the list.
    public IReadOnlyList<RoomTrait> Traits => traits;

    [SerializeField] private RoomAvailability availability = RoomAvailability.Open;
    [SerializeField] private ElevatorStatus elevatorStatus = ElevatorStatus.Working;

    [SerializeField] private GameObject closedOverlay;
    [SerializeField] private TMP_Text statusText;

    public RoomAvailability Availability => availability;
    public ElevatorStatus ElevatorStatus => elevatorStatus;

    public bool IsClosed => availability == RoomAvailability.Closed;
    public bool IsBrokenElevator =>
        slotType == SlotType.Elevator &&
        elevatorStatus == ElevatorStatus.Broken;

    [Header("Refs")]

    // Text component that shows the room number on screen.
    [SerializeField] private TMP_Text roomNumberText;

    // Where the guest card should sit when placed in this room.
    [SerializeField] private Transform cardAnchor;
    [SerializeField] private bool compactGuestPresentation;

    internal bool UsesCompactGuestPresentation => compactGuestPresentation;

    // Button reference, currently not used much, but useful if needed later.
    [SerializeField] private Button button;

    [Header("Trait Icons")]

    // Database that knows which sprite/icon belongs to each RoomTrait.
    [SerializeField] private RoomTraitIconDatabase traitIconDatabase;

    // Parent object that holds all the trait icons for this room.
    [SerializeField] private Transform traitIconContainer;

    // Prefab used to create each trait icon.
    [SerializeField] private GameObject traitIconPrefab;

    [Header("Hover Scale")]

    // The object that visually scales when hovering.
    [SerializeField] private RectTransform scaleTarget;

    // How large the room becomes on hover.
    [SerializeField] private float hoverScale = 1.1f;

    // How quickly the room scales up/down.
    [SerializeField] private float scaleSpeed = 10f;

    // The guest card currently placed in this room.
    // Only this script can set it directly.
    public GuestCard CurrentCard { get; private set; }

    // Public shortcuts so other scripts can read room info.
    public string RoomNumber => roomNumber;
    public SlotType Type => slotType;

    // Returns true if this slot is an elevator.
    public bool IsElevator => slotType == SlotType.Elevator;

    // Returns true if this slot can accept guests.
    // Elevators cannot accept guests.
    public bool CanAcceptGuest => slotType == SlotType.Room && availability == RoomAvailability.Open;

    public int FloorIndex => floorIndex;
    public int ColumnIndex => columnIndex;

    // Reference back to the GameManager.
    // This lets the room tell the GameManager when it was clicked.
    private GameManager gameManager;

    // The normal scale of the room.
    private Vector3 baseScale;

    // The scale the room is trying to move toward.
    private Vector3 targetScale;

    private void Awake()
    {
        // If no scale target was assigned, use this object's RectTransform.
        if (scaleTarget == null)
            scaleTarget = transform as RectTransform;

        // Save the starting scale so we can return to it after hover.
        if (scaleTarget != null)
        {
            baseScale = scaleTarget.localScale;
            targetScale = baseScale;
        }
    }

    private void Update()
    {
        if (scaleTarget == null)
            return;

        // Smoothly scale the room toward the target scale.
        // This creates the hover grow/shrink animation.
        scaleTarget.localScale = Vector3.Lerp(
            scaleTarget.localScale,
            targetScale,
            Time.deltaTime * scaleSpeed
        );
    }

    // Called by GameManager when the room is created.
    // It fills this RoomSlot with data from the level.
    public void Initialize(GameManager manager, LevelRoomEntry data)
    {
        gameManager = manager;

        roomNumber = data.roomNumber;
        slotType = data.slotType;
        floorIndex = data.floorIndex;
        columnIndex = data.columnIndex;
        availability = data.availability;
        elevatorStatus = data.elevatorStatus;
        RefreshAvailabilityVisuals();

        // Copy traits from the level data into this room.
        traits.Clear();
        if (data.traits != null)
            traits.AddRange(data.traits);

        // Update the visible room number text.
        if (roomNumberText != null)
            roomNumberText.text = roomNumber;

        // Create the visual trait icons.
        RefreshTraitIcons();
    }

    // Called automatically when the player clicks this room.
    public void OnPointerClick(PointerEventData eventData)
    {
        if (gameManager == null || eventData == null)
            return;

        // Left click tells GameManager this room was left-clicked.
        if (eventData.button == PointerEventData.InputButton.Left)
        {
            gameManager.OnRoomLeftClicked(this);
        }
        // Right click tells GameManager this room was right-clicked.
        else if (eventData.button == PointerEventData.InputButton.Right)
        {
            gameManager.OnRoomRightClicked(this);
        }
    }

    // Called when the mouse enters this room.
    public void OnPointerEnter(PointerEventData eventData)
    {
        // Make the room grow slightly.
        if (!IsClosed)
            targetScale = baseScale * hoverScale;
    }

    // Called when the mouse leaves this room.
    public void OnPointerExit(PointerEventData eventData)
    {
        // Return the room to normal size.
        targetScale = baseScale;
    }

    // Returns true if a guest card is currently placed here.
    public bool HasCard()
    {
        return CurrentCard != null;
    }

    // Places a guest card in this room.
    public void SetCard(GuestCard card)
    {
        // Do not allow cards to be placed in elevators.
        if (!CanAcceptGuest)
            return;

        CurrentCard = card;
    }

    // Removes the current guest card reference from this room.
    public void ClearCard()
    {
        CurrentCard = null;
    }

    // Returns the transform where the guest card should visually attach.
    public Transform GetCardAnchor()
    {
        return cardAnchor != null ? cardAnchor : transform;
    }

    // Returns a readable name for logs/debug messages.
    public string GetHolderName()
    {
        return IsElevator ? "Elevator" : $"Room {roomNumber}";
    }

    // Checks if this room has a specific trait.
    // The staircase is decoration under the existing room cell, outside its hit rectangle.
    internal void AddStaircase(int direction)
    {
        var tile = new GameObject("Staircase", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        tile.transform.SetParent(transform, false);
        var rect = (RectTransform)tile.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(68f, 108f);
        rect.anchoredPosition = new Vector2(direction * 146f, 0f);
        var background = tile.GetComponent<UnityEngine.UI.Image>();
        background.color = new Color32(195, 191, 211, 255);
        background.raycastTarget = false;

        var glyph = new GameObject("Stair glyph", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        glyph.transform.SetParent(rect, false);
        var glyphRect = (RectTransform)glyph.transform;
        glyphRect.sizeDelta = new Vector2(45f, 45f);
        var image = glyph.GetComponent<UnityEngine.UI.Image>();
        image.sprite = traitIconDatabase != null ? traitIconDatabase.GetIcon(RoomTrait.NearStairs) : null;
        image.preserveAspect = true;
        image.raycastTarget = false;
    }

    private static bool IsHeaderTrait(RoomTrait trait) =>
        trait != RoomTrait.NearElevator && trait != RoomTrait.NearStairs;

    private List<RoomTrait> HeaderTraits() =>
        RoomTraitUtility.InDisplayOrder(traits).Where(IsHeaderTrait).ToList();

    internal RectTransform TutorialAmenity(RoomTrait trait)
    {
        // Proximity has no header icon. Highlight the applicable room instead.
        if (!IsHeaderTrait(trait))
            return CanAcceptGuest && HasTrait(trait) ? transform as RectTransform : null;

        int index = HeaderTraits().IndexOf(trait);
        return traitIconContainer != null && index >= 0 && index < traitIconContainer.childCount
            ? traitIconContainer.GetChild(index) as RectTransform : null;
    }

    public bool HasTrait(RoomTrait trait)
    {
        return traits.Contains(trait);
    }

    // Replaces all room traits with a new list.
    public void SetTraits(List<RoomTrait> newTraits)
    {
        traits.Clear();

        if (newTraits != null)
            traits.AddRange(newTraits);

        RefreshTraitIcons();
    }

    // Adds one trait to the room if it does not already have it.
    public void AddTrait(RoomTrait trait)
    {
        if (!traits.Contains(trait))
        {
            traits.Add(trait);
            RefreshTraitIcons();
        }
    }

    // Removes one trait from the room.
    public void RemoveTrait(RoomTrait trait)
    {
        if (traits.Remove(trait))
            RefreshTraitIcons();
    }

    // Checks if this room is next to another room.
    // Right now, adjacency means:
    // - same floor
    // - column is exactly 1 space apart
    public bool IsAdjacentTo(RoomSlot other) =>
        other != null && PuzzleRules.AreAdjacent(floorIndex, columnIndex, other.floorIndex, other.columnIndex);

    public bool MatchesFloorPreference(FloorPreference preference) =>
        PuzzleRules.MatchesFloor(floorIndex, preference);

    public bool IsNoiseAdjacentTo(RoomSlot other) =>
        other != null && PuzzleRules.AreNoiseAdjacent(floorIndex, columnIndex, other.floorIndex, other.columnIndex);

    // Rebuilds the little icons shown on the room.
    private float? normalTraitIconSpacing;

    private void RefreshTraitIcons()
    {
        // If anything important is missing, stop.
        if (traitIconContainer == null || traitIconPrefab == null || traitIconDatabase == null)
            return;

        // Delete old icons first so we do not duplicate them.
        for (int i = traitIconContainer.childCount - 1; i >= 0; i--)
        {
            Destroy(traitIconContainer.GetChild(i).gameObject);
        }

        // Elevators do not show room trait icons.
        if (IsElevator)
            return;

        var visible = HeaderTraits();
        if (traitIconContainer.TryGetComponent(out HorizontalLayoutGroup row) &&
            traitIconContainer is RectTransform rowRect &&
            traitIconPrefab.transform is RectTransform iconRect &&
            visible.Count > 1)
        {
            normalTraitIconSpacing ??= row.spacing;
            float usableWidth = rowRect.rect.width - row.padding.horizontal;
            float fittingSpacing = (usableWidth - iconRect.rect.width * visible.Count) / (visible.Count - 1);
            row.spacing = Mathf.Clamp(fittingSpacing, 0f, normalTraitIconSpacing.Value);
        }

        // Create one icon for each visible amenity.
        foreach (RoomTrait trait in visible)
        {

            // Spawn the icon prefab inside the icon container.
            GameObject iconObj = Instantiate(traitIconPrefab, traitIconContainer);

            // Ask the database for the correct sprite.
            Sprite iconSprite = traitIconDatabase.GetIcon(trait);

            // Preferred method: use your TraitIconUI component.
            TraitIconUI iconUI = iconObj.GetComponent<TraitIconUI>();
            if (iconUI != null)
            {
                iconUI.SetSprite(iconSprite);
            }
            else
            {
                // Backup method: directly set the Image component.
                Image image = iconObj.GetComponent<Image>();
                if (image != null)
                {
                    image.sprite = iconSprite;
                    image.enabled = iconSprite != null;
                }
            }
        }
    }

    private void RefreshAvailabilityVisuals()
    {
        bool unavailable =
     availability != RoomAvailability.Open ||
     IsBrokenElevator;

        if (!IsElevator)
        {
            if (traitIconContainer != null)
                traitIconContainer.gameObject.SetActive(!IsClosed);
            var placement = transform.Find("GuestPlacementArea");
            if (placement != null)
                placement.gameObject.SetActive(!IsClosed);
            if (roomNumberText != null)
            {
                var header = roomNumberText.transform.parent.Find("Image");
                if (header != null && header.TryGetComponent<Image>(out var background))
                    background.color = IsClosed ? new Color32(68, 78, 91, 255) : Color.white;
                roomNumberText.color = IsClosed ? Color.white : new Color32(31, 46, 66, 255);
                roomNumberText.rectTransform.anchoredPosition = new Vector2(0, IsClosed ? 0 : 14);
            }
        }

        if (closedOverlay != null)
            closedOverlay.SetActive(unavailable);

        if (statusText != null)
        {
            statusText.gameObject.SetActive(unavailable);

            if (availability == RoomAvailability.Closed)
            {
                statusText.text = "CLOSED";
            }
            else if (IsBrokenElevator)
            {
                statusText.text = "BROKEN";
            }
        }
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (CurrentCard == null)
            return;

        CurrentCard.OnBeginDrag(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (CurrentCard == null)
            return;

        CurrentCard.OnDrag(eventData);
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        if (CurrentCard == null)
            return;

        CurrentCard.OnEndDrag(eventData);
    }
}
