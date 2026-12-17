using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class TraitTooltipPanel : MonoBehaviour
{
    public static TraitTooltipPanel Instance { get; private set; }

    [Header("Panel")]
    [SerializeField] private GameObject root;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text subtitleText;

    [Header("Content")]
    [SerializeField] private Transform rowContainer;
    [SerializeField] private TooltipTraitRowUI rowPrefab;

    [Header("Icons")]
    [SerializeField] private RoomTraitIconDatabase traitIconDatabase;
    [SerializeField] private FloorPreferenceIconDatabase floorPreferenceIconDatabase;
    [SerializeField] private GuestBehaviorIconDatabase behaviorIconDatabase;
    [SerializeField] private GuestRequirementIconDatabase requirementIconDatabase;
    [SerializeField] private GuestAdjacencyPreferenceIconDatabase adjacencyIconDatabase;

    private const float HeaderHeight = 84f;
    private const float RowHeight = 36f;
    private const float Padding = 12f;

    private RectTransform panel;
    private RectTransform content;
    private ScrollRect scroll;
    private RectTransform lowestRoom;
    private int shownRows;

    internal void SetHotelBoundary(RectTransform room) => lowestRoom = room;
    private Rect lastSafeArea;
    private bool recheckAfterLayout;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        ConfigureLayout();
        Hide();
    }

    public void ShowRoom(RoomSlot room)
    {
        if (room == null)
            return;

        string title = room.IsElevator ? room.RoomNumber : $"Room {room.RoomNumber}";
        string subtitle;

        if (room.IsElevator && room.IsBrokenElevator)
            subtitle = "Broken Elevator";
        else if (room.IsClosed)
            subtitle = "Closed Room";
        else if (room.IsElevator)
            subtitle = "Elevator";
        else
            subtitle = "Amenities";

        ShowRoomContent(title, subtitle, room.IsClosed ? null : room.Traits);
    }

    public void ShowGuest(GuestCard guest)
    {
        if (guest == null)
            return;

        ShowGuestContent(
    guest.DisplayName,
    "Guest Preferences",
    guest.PreferredTraits,
    guest.PreferredFloorPreferences,
    guest.BehaviorTraits,
    guest.Requirements,
    guest.AdjacencyPreferences
);
    }

    private void ShowRoomContent(string title, string subtitle, IReadOnlyList<RoomTrait> traits)
    {
        ShowRoot(title, subtitle);
        ClearRows();

        if (traits != null)
            foreach (RoomTrait trait in RoomTraitUtility.InDisplayOrder(traits))
                AddTraitRow(trait);

        ResizeToContent();
    }

    private void ShowGuestContent(
    string title,
    string subtitle,
    IReadOnlyList<RoomTrait> traits,
    IReadOnlyList<FloorPreference> floorPreferences,
    IReadOnlyList<GuestBehaviorTrait> behaviorTraits,
    IReadOnlyList<GuestRequirement> requirements,
    IReadOnlyList<GuestAdjacencyPreference> adjacencyPreferences)
    {
        ShowRoot(title, subtitle);
        ClearRows();

        if (traits != null)
            foreach (RoomTrait trait in RoomTraitUtility.InDisplayOrder(traits))
                AddTraitRow(trait);

        if (floorPreferences != null)
            foreach (FloorPreference preference in floorPreferences)
                AddFloorPreferenceRow(preference);

        if (behaviorTraits != null)
            foreach (GuestBehaviorTrait behavior in behaviorTraits)
                AddBehaviorRow(behavior);

        if (requirements != null)
            foreach (GuestRequirement requirement in requirements)
                AddRequirementRow(requirement);

        if (adjacencyPreferences != null)
            foreach (GuestAdjacencyPreference preference in adjacencyPreferences)
                AddAdjacencyRow(preference);

        ResizeToContent();
    }

    private void ShowRoot(string title, string subtitle)
    {
        if (root != null)
            root.SetActive(true);

        if (titleText != null)
            titleText.text = title;

        if (subtitleText != null)
            subtitleText.text = subtitle;
    }

    private void ConfigureLayout()
    {
        panel = root != null ? root.transform as RectTransform : null;
        content = rowContainer as RectTransform;
        if (panel == null || content == null)
            return;

        panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.zero;
        ConfigureHeader(titleText, -4f, 43f);
        ConfigureHeader(subtitleText, -47f, 28f);

        var viewportObject = new GameObject("Tooltip Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        viewportObject.GetComponent<Image>().color = Color.clear;
        var viewport = (RectTransform)viewportObject.transform;
        viewport.SetParent(panel, false);
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.offsetMin = new Vector2(Padding, Padding);
        viewport.offsetMax = new Vector2(-Padding, -HeaderHeight);

        content.SetParent(viewport, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        content.sizeDelta = Vector2.zero;
        if (content.TryGetComponent(out VerticalLayoutGroup layout))
        {
            layout.padding = new RectOffset();
            layout.spacing = 0f;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandHeight = false;
        }

        scroll = viewportObject.GetComponent<ScrollRect>();
        scroll.content = content;
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = RowHeight;
    }

    private static void ConfigureHeader(TMP_Text text, float top, float height)
    {
        if (text == null)
            return;

        RectTransform rect = text.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 1f);
        rect.sizeDelta = new Vector2(-2f * Padding, height);
        rect.anchoredPosition = new Vector2(0f, top);
        text.margin = Vector4.zero;
        text.alignment = TextAlignmentOptions.Left;
    }

    private void ResizeToContent(bool resetScroll = true)
    {
        if (panel == null || content == null || !(panel.parent is RectTransform parent))
            return;

        Canvas canvas = panel.GetComponentInParent<Canvas>();
        Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        lastSafeArea = Screen.safeArea;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, lastSafeArea.min, camera, out Vector2 min);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, lastSafeArea.max, camera, out Vector2 max);
        min = Vector2.Max(min, parent.rect.min);
        max = Vector2.Min(max, parent.rect.max);

        float safeWidth = Mathf.Max(1f, max.x - min.x - 2f * Padding);
        float safeHeight = Mathf.Max(1f, max.y - min.y - 2f * Padding);
        // Keep the compact panel below the hotel, including on three-floor layouts.
        if (lowestRoom != null)
        {
            var corners = new Vector3[4];
            lowestRoom.GetWorldCorners(corners);
            float clearance = parent.InverseTransformPoint(corners[0]).y - min.y - 2f * Padding;
            if (clearance > HeaderHeight + RowHeight + Padding)
                safeHeight = Mathf.Min(safeHeight, clearance);
        }
        // Use one uniform pitch for all labels. Scroll only if even compact rows cannot fit.
        float pitch = Mathf.Clamp((safeHeight - HeaderHeight - Padding) / Mathf.Max(1, shownRows), 22f, RowHeight);
        foreach (Transform row in content)
            if (row.gameObject.activeSelf)
                row.GetComponent<TooltipTraitRowUI>().SetRowHeight(pitch);
        float rowsHeight = shownRows * pitch;
        panel.anchoredPosition = min - parent.rect.min + Vector2.one * Padding;
        panel.sizeDelta = new Vector2(Mathf.Min(300f, safeWidth),
            Mathf.Min(HeaderHeight + rowsHeight + Padding, safeHeight));
        content.sizeDelta = new Vector2(0f, rowsHeight);
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        if (scroll != null)
        {
            scroll.vertical = rowsHeight > scroll.viewport.rect.height + 0.01f;
            if (resetScroll || !scroll.vertical)
            {
                scroll.StopMovement();
                content.anchoredPosition = Vector2.zero;
            }
        }
    }

    private void LateUpdate()
    {
        if (root == null || !root.activeInHierarchy)
            return;

        // On resize the hotel grid can settle a frame after the safe area changes.
        bool resized = Screen.safeArea != lastSafeArea;
        if (resized || recheckAfterLayout)
            ResizeToContent(false);
        recheckAfterLayout = resized;
    }

    private void AddTraitRow(RoomTrait trait)
    {
        TooltipTraitRowUI row = Instantiate(rowPrefab, rowContainer);
        shownRows++;
        Sprite icon = traitIconDatabase != null ? traitIconDatabase.GetIcon(trait) : null;
        row.SetData(icon, RoomTraitUtility.GetDisplayName(trait));
    }

    private void AddFloorPreferenceRow(FloorPreference preference)
    {
        TooltipTraitRowUI row = Instantiate(rowPrefab, rowContainer);
        shownRows++;
        Sprite icon = floorPreferenceIconDatabase != null ? floorPreferenceIconDatabase.GetIcon(preference) : null;
        string label = FloorPreferenceUtility.GetDisplayName(preference);
        row.SetData(icon, label);
    }

    private void AddBehaviorRow(GuestBehaviorTrait behavior)
    {
        TooltipTraitRowUI row = Instantiate(rowPrefab, rowContainer);
        shownRows++;

        Sprite icon = behaviorIconDatabase != null
            ? behaviorIconDatabase.GetIcon(behavior)
            : null;

        string label = GuestBehaviorTraitUtility.GetDisplayName(behavior);

        row.SetData(icon, label);
    }

    private void AddRequirementRow(GuestRequirement requirement)
    {
        TooltipTraitRowUI row = Instantiate(rowPrefab, rowContainer);
        shownRows++;
        Sprite icon = requirementIconDatabase != null ? requirementIconDatabase.GetIcon(requirement) : null;
        string label = GuestRequirementUtility.GetDisplayName(requirement);
        row.SetData(icon, label);
    }

    private void AddAdjacencyRow(GuestAdjacencyPreference preference)
    {
        TooltipTraitRowUI row = Instantiate(rowPrefab, rowContainer);
        shownRows++;

        Sprite icon = adjacencyIconDatabase != null
            ? adjacencyIconDatabase.GetIcon(preference.type)
            : null;

        string label = GuestAdjacencyPreferenceUtility.GetDisplayName(preference);

        row.SetData(icon, label);
    }

    public void Hide()
    {
        if (root != null)
            root.SetActive(false);

        ClearRows();
    }

    private void ClearRows()
    {
        shownRows = 0;
        if (rowContainer == null)
            return;

        for (int i = rowContainer.childCount - 1; i >= 0; i--)
        {
            GameObject row = rowContainer.GetChild(i).gameObject;
            row.SetActive(false);
            Destroy(row);
        }
    }
}
