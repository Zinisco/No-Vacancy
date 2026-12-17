using UnityEngine;
using UnityEngine.UI;
using TMPro;
using static DirectoryUI;

internal sealed class HotelDirectory
{
    private readonly LevelProgressManager progress;
    private readonly MainMenuUI menu;
    private readonly RectTransform root;
    private readonly ScrollRect scroll;
    private readonly TMP_Text identity, detail, actionText;
    private readonly Button launch;
    private RectTransform selected;
    private int chapter, number;
    private const float Pitch = 240;
    private const float ViewHeight = 720;

    internal HotelDirectory(MainMenuUI owner, RectTransform panel, LevelProgressManager manager)
    {
        menu = owner;
        root = panel;
        progress = manager;
        Label(root, "Title", "Hotel Directory", -445, 464, 650, 90, 60, Paper, true, true);
        Star(root, 535, 464, 40, Brass);
        Label(root, "Campaign stars", $"{progress.CampaignStars} / {progress.CampaignMaximumStars}",
            665, 464, 210, 58, 38, Paper, true);
        Box(root, "Top rail", 0, 402, 1540, 3, Brass);

        var view = Box(root, "Floors", -20, 26, 1500, ViewHeight, Ink, true);
        view.gameObject.AddComponent<RectMask2D>();
        scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view;
        scroll.horizontal = false;
        scroll.scrollSensitivity = 60;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        int count = 0;
        for (int c = 0; c < progress.ChapterCount; c++)
            if (progress.ChapterLength(c) > 0)
                count++;
        var content = Box(view, "Hotel", 0, 0, 1500, Mathf.Max(ViewHeight, count * Pitch), Color.clear);
        content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, 0);
        scroll.content = content;

        var track = Box(root, "Scrollbar", 758, 26, 24, ViewHeight, Slate, true);
        var bar = track.gameObject.AddComponent<Scrollbar>();
        var handle = Box(track, "Handle", 0, 0, 0, 0, Brass, true);
        bar.direction = Scrollbar.Direction.BottomToTop;
        bar.handleRect = handle;
        bar.targetGraphic = handle.GetComponent<Image>();
        scroll.verticalScrollbar = bar;

        Box(root, "Bottom rail", 0, -352, 1540, 3, Brass);
        Action(root, "Back", "Back", -660, -437, 220, 76, Slate, Paper, menu.ClosePanel);
        identity = Label(root, "Selection", "", -75, -410, 840, 54, 36, Paper, true, true);
        detail = Label(root, "Best", "", -75, -462, 840, 48, 28, Brass, false, true);
        launch = Action(root, "Launch", "Play Level", 605, -437, 330, 82, Brass, Ink, Launch);
        actionText = launch.GetComponentInChildren<TMP_Text>();
        launch.interactable = false;

        var focus = progress.DirectoryReturn ?? progress.CampaignDestination;
        float center = 0;
        int floor = 0;
        for (int c = 0; c < progress.ChapterCount; c++)
        {
            int length = progress.ChapterLength(c);
            if (length == 0)
                continue;
            float y = (++floor - .5f) * Pitch;
            var row = Box(content, $"Chapter {c + 1}", 0, y, 1500, 224, Paper);
            row.anchorMin = row.anchorMax = new Vector2(.5f, 0);
            Label(row, "Floor", $"CHAPTER  {c + 1}", -548, 65, 332, 36, 24, Teal, true, true);
            Label(row, "Title", progress.ChapterTitle(c), -548, 4, 332, 84, 33, Ink, true, true);
            Star(row, -700, -65, 31, Teal);
            Label(row, "Total", $"{progress.ChapterStars(c)} / {progress.ChapterMaximumStars(c)}",
                -538, -65, 268, 42, 28, Ink, false, true);
            float step = 1104f / length;
            for (int n = 1; n <= length; n++)
            {
                var door = Door(row, c, n, -374 + (n - .5f) * step, Mathf.Min(158, step - 12));
                if (focus == (c, n) || (!focus.HasValue && floor == count && n == length))
                {
                    Select(c, n, door);
                    center = y;
                }
            }
        }
        Canvas.ForceUpdateCanvases();
        scroll.verticalNormalizedPosition = Mathf.Clamp01((center - ViewHeight / 2) /
            Mathf.Max(1, content.rect.height - ViewHeight));
    }

    private RectTransform Door(Transform row, int c, int n, float x, float width)
    {
        var state = progress.GetLevelState(c, n);
        bool locked = state == CampaignLevelState.Locked;
        bool next = state == CampaignLevelState.Available;
        var paint = locked ? (Color)new Color32(210, 213, 211, 255) : next ? Brass : Teal;
        var lettering = locked ? Slate : next ? Ink : Paper;
        var frame = Box(row, $"Room {c + 1}-{n}", x, 0, width, 204, Paper);
        var door = Action(frame, "Door", null, 0, 0, width - 12, 192, paint, lettering,
            () => Select(c, n, frame));
        var colors = door.colors;
        colors.disabledColor = Color.white;
        door.colors = colors;
        door.interactable = !locked;
        var face = door.transform;
        Box(face, "Plaque", 0, 52, 99, 46, locked ? Paper : Ink);
        Label(face, "Number", $"{c + 1}-{n}", 0, 52, 96, 45, 30, locked ? Ink : Paper, true);
        Box(face, "Handle", 52, -9, 15, 8, locked ? Slate : next ? Ink : Brass);
        if (locked)
        {
            Box(face, "Shackle", 0, -22, 30, 27, Slate);
            Box(face, "Opening", 0, -24, 16, 16, paint);
            Box(face, "Lock", 0, -46, 44, 32, Slate);
            Box(face, "Keyhole", 0, -46, 6, 13, Paper);
        }
        else if (next)
            Label(face, "Next", "NEXT", 0, -42, width - 20, 44, 28, Ink, true);
        else if (progress.BestStars(c, n) is int best)
        {
            for (int i = 0; i < best; i++)
                Star(face, (i - (best - 1) * .5f) * 25, -45, 25, Brass);
        }
        else
        {
            Box(face, "Check", -12, -48, 24, 7, Paper).localRotation = Quaternion.Euler(0, 0, -45);
            Box(face, "Check", 9, -41, 43, 7, Paper).localRotation = Quaternion.Euler(0, 0, 45);
        }
        return frame;
    }

    private void Select(int c, int n, RectTransform frame)
    {
        var state = progress.GetLevelState(c, n);
        if (state == CampaignLevelState.Locked)
            return;
        if (selected != null)
            selected.GetComponent<Image>().color = Paper;
        selected = frame;
        selected.GetComponent<Image>().color = Ink;
        chapter = c;
        number = n;
        identity.text = progress.ChapterTitle(c);
        var rating = progress.BestStars(c, n);
        bool replay = state == CampaignLevelState.Completed;
        detail.text = $"Chapter {c + 1}   /   Level {n}" +
            (rating.HasValue ? $"     •     Best {rating} of 5" : replay ? "     •     Completed" : "");
        actionText.text = replay ? "Replay Level" : "Play Level";
        launch.interactable = true;
    }

    private void Launch()
    {
        menu.Launch(() => progress.GetLevelState(chapter, number) == CampaignLevelState.Completed
            ? progress.TryReplay(chapter, number)
            : progress.CampaignDestination == (chapter, number) && progress.TryContinue());
    }
}
