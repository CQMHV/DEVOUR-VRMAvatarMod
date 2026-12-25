// SPDX-License-Identifier: AGPL-3.0-only
using Devour.ModSettingsMenu;
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Rendering;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using static Devour.VRMAvatarMod.UI.Appearance;

namespace Devour.VRMAvatarMod.UI;

internal sealed class Wardrobe(Session session) : ICustomPage
{
    private const float Width = 850, Height = 462;
    private static readonly Target[] Categories = [Target.Player, Target.Boss, Target.Demon, Target.Offering];
    private static readonly Color Warm = new(1f, .78f, .53f, 1);
    private readonly Button[] tabs = new Button[4], slots = new Button[8];
    private readonly Card[] cards = new Card[ModelSelection.PageSize];
    private readonly List<Button> viewControls = new();
    private CustomPageContext context;
    private RectTransform panel;
    private Text style, name, author, status, pagination, placeholder;
    private RawImage portrait;
    private Button previous, next, follow, stock, apply, refresh;
    private Button stand, idle, prevIdle, nextIdle;
    private readonly Button[] scenes = new Button[8];
    private Button mapName, mapPrev, mapNext, seatSelect, partner;
    private int mapIndex;
    private PreviewSequence[] sequences;
    private bool showPartner = true;
    private Button play, loop, cinema, countSelect;
    private int players = 1;
    private Image backdrop;
    private RawImage screen;
    private Text loadingScene, loadingLabel;
    private Image loadingShade;
    private float panelScale;
    private float lastPosition = -1;
    private int lastTenth = -1;
    private readonly record struct Transport(PreviewStage Stage, Ending Ending, int Count, bool Full,
        bool Loading, bool Offer, bool Ready, bool Running, bool Loop, float Duration);
    private Transport? transport;
    private readonly record struct Controls(ModelSelection Draft, string Choice, Entry Desired, PreviewStage Stage,
        bool Busy, string Message, bool Failed, bool Missing, bool Stock, bool Preparing, bool MotionError,
        bool CinemaError, bool Portrait, IdleProfile? Pose);
    private Controls? controls;
    private Slider timeline;
    private Text time;
    private PoseChoice pose;
    private Catalog catalog;
    private Target category;
    private Target[] targets;
    private ModelSelection draft;
    private Entry desired, loading;
    private Task<Model> pending;
    private PreviewStage stage;
    private bool failed, disposed, missing, stockPreview;
    private string Current => draft.Slot == Target.Player ? Plugin.Selection.Value : session.SelectedId(draft.Slot);
    private static string T(string key) => Strings.Get(key);
    private static Text Caption(Button button) => button.transform.Find("Text").GetComponent<Text>();

    public void Open(CustomPageContext page)
    {
        session.WardrobeOpen = true;
        context = page;
        var menu = Object.FindObjectOfType<Horror.Menu>();
        style = menu && menu.outfitTitle ? menu.outfitTitle : page.TitleStyle;
        panel = Element(page.Root, "VRM", 0, 0, Width, Height);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, .5f);
        panel.anchoredPosition = Vector2.zero;
        Fit();
        Panel(0, 56, 191, 350);
        Panel(556, 56, 294, 350);
        TextAt(T("page.models"), 3, 4, 185, 38, 23, TextAnchor.MiddleLeft);
        string[] titles = ["role.player", "tab.boss", "tab.minion", "tab.offering"];
        for (int i = 0; i < tabs.Length; i++)
        {
            int index = i;
            tabs[i] = ButtonAt(T(titles[i]), 194 + 137 * i, 5, 129, 36, () => Category(Categories[index]));
        }
        for (int i = 0; i < slots.Length; i++)
        {
            int index = i;
            slots[i] = ButtonAt("", 9, 69 + 41 * i, 173, 36, () => Select(targets[index]));
        }

        mapPrev = ButtonAt("<", 6, 62, 26, 32, () => Map(-1));
        mapName = ButtonAt("", 33, 62, 125, 32, () => Map(1));
        mapNext = ButtonAt(">", 159, 62, 26, 32, () => Map(1));
        for (int i = 0; i < scenes.Length; i++)
        {
            int index = i;
            scenes[i] = ButtonAt("", 9, 98 + 34 * i, 173, 32, () => Choose(sequences[index], 0));
        }
        seatSelect = ButtonAt("", 9, 371, 85, 30, () =>
        {
            if (pose.Selected is { Sequence: { } seq } p) Choose(seq, (p.Seat + 1) % seq.Seats);
        });
        partner = ButtonAt(T("tab.boss"), 98, 371, 84, 30, () =>
        {
            if (pose.Selected is not { Sequence: { Paired: true } seq } p) return;
            showPartner = !showPartner;
            Choose(seq, p.Seat);
        });
        stand = ButtonAt(T("pose.standing"), 207, 55, 89, 31, () => { pose.Stand(); SetPose(); });
        prevIdle = ButtonAt("<", 301, 55, 30, 31, () => { pose.Step(-1); SetPose(); });
        idle = ButtonAt(T("pose.idle"), 334, 55, 176, 31, () =>
        {
            if (category == Target.Player) pose.Choose(new(PreviewScene.Idle));
            else if (pose.Selected == null) pose.Step(1);
            SetPose();
        });
        nextIdle = ButtonAt(">", 513, 55, 30, 31, () => { pose.Step(1); SetPose(); });
        portrait = Element(panel, "Preview", 256, 89, 237, 316).gameObject.AddComponent<RawImage>();
        portrait.enabled = false;
        placeholder = TextAt("", 207, 176, 335, 78, 18);
        loadingShade = Element(panel, "Loading", 207, 201, 335, 62).gameObject.AddComponent<Image>();
        loadingShade.color = new Color(.04f, .025f, .02f, .93f);
        loadingShade.raycastTarget = false;
        loadingLabel = TextAt("", 214, 203, 321, 58, 17);
        loadingLabel.resizeTextForBestFit = true;
        loadingLabel.resizeTextMinSize = 11;
        loadingLabel.resizeTextMaxSize = 17;
        loadingLabel.color = Warm;
        loadingLabel.raycastTarget = false;
        loadingShade.enabled = loadingLabel.enabled = false;
        string[] symbols = ["<", "−", "+", ">"];
        for (int i = 0; i < symbols.Length; i++)
        {
            int index = i;
            viewControls.Add(ButtonAt(symbols[i], 202 + i * 36, 409, 34, 30, () =>
                stage?.Adjust(index == 0 ? -22.5f : index == 3 ? 22.5f : 0,
                    index == 1 ? -.2f : index == 2 ? .2f : 0)));
        }

        play = ButtonAt(T("pose.play"), 350, 409, 92, 30, () => stage?.Playback?.Toggle(Time.unscaledTime));
        loop = ButtonAt(T("pose.loop"), 445, 409, 99, 30, () =>
        {
            if (stage?.Playback is { } track) track.Loop = !track.Loop;
        });
        CreateTimeline();
        name = TextAt("", 568, 62, 270, 26, 18);
        author = TextAt("", 568, 88, 270, 18, 12);
        var template = menu && menu.outfitSelectionPrefab ? menu.outfitSelectionPrefab.transform : null;
        for (int i = 0; i < cards.Length; i++)
        {
            int index = i;
            var button = ButtonAt("", 571 + 90 * (i % 3), 114 + 90 * (i / 3), 84, 84, () =>
            {
                draft.Choose(draft.Card(index));
                Preview();
            });
            cards[i] = new Card(button, style, template);
        }
        previous = ButtonAt("<", 571, 296, 46, 27, () => Move(-1));
        pagination = TextAt("", 620, 296, 166, 27, 13);
        next = ButtonAt(">", 789, 296, 46, 27, () => Move(1));
        status = TextAt("", 565, 324, 276, 31, 12);
        follow = ButtonAt(T("action.follow"), 571, 360, 128, 33, () => { draft.Follow(); Preview(); });
        stock = ButtonAt(T("model.original"), 707, 360, 128, 33, () => { draft.Stock(); Preview(); });
        refresh = ButtonAt(T("action.refresh"), 9, 409, 173, 33, () => session.Refresh(browse: true));
        apply = ButtonAt(T("action.apply"), 569, 409, 145, 33, Apply);
        backdrop = Element(panel, "Cinema", 0, 0, Width, Height).gameObject.AddComponent<Image>();
        backdrop.color = Color.black;
        screen = Element(backdrop.rectTransform, "Screen", 97, 0, 656, 369).gameObject.AddComponent<RawImage>();
        loadingScene = TextAt(Strings.Get("status.load", T("pose.cinema")), 150, 160, 550, 48, 19);
        loadingScene.transform.SetParent(backdrop.transform, false);
        backdrop.gameObject.SetActive(false);
        countSelect = ButtonAt("", 98, 371, 84, 30, () =>
        {
            if (pose.Selected?.Sequence?.Ending is { } ending) players = ending.NextCount(players);
        });
        cinema = ButtonAt(T("pose.cinema"), 9, 409, 173, 33, () => stage?.ToggleCinema(players));
        foreach (var control in new Transform[] { play.transform, loop.transform, timeline.transform, time.transform })
            control.SetAsLastSibling();
        Category(Target.Player);
    }

    private void CreateTimeline()
    {
        var root = Element(panel, "Timeline", 207, 373, 220, 30);
        root.gameObject.AddComponent<Image>().color = Color.clear;
        var line = Element(root, "Track", 0, 13, 220, 4);
        var background = line.gameObject.AddComponent<Image>();
        background.color = new Color(.32f, .28f, .22f, 1);
        background.raycastTarget = false;
        var fill = Element(line, "Fill", 0, 0, 0, 0);
        fill.gameObject.AddComponent<Image>().color = Warm;
        var handle = Element(Element(root, "Travel", 0, 6, 220, 18), "Handle", 0, 0, 7, 0);
        handle.pivot = new Vector2(.5f, .5f);
        var thumb = handle.gameObject.AddComponent<Image>();
        thumb.color = Warm;
        timeline = root.gameObject.AddComponent<Slider>();
        timeline.minValue = 0;
        timeline.maxValue = 1;
        timeline.targetGraphic = thumb;
        timeline.handleRect = handle;
        timeline.fillRect = fill;
        timeline.onValueChanged = new Slider.SliderEvent();
        timeline.onValueChanged.AddListener((UnityEngine.Events.UnityAction<float>)(Action<float>)(v => stage?.Seek(v)));
        time = TextAt("", 430, 373, 115, 30, 13);
    }

    private void UpdatePlayback()
    {
        var track = stage?.Playback;
        bool full = stage?.Full == true;
        bool loadingSet = stage?.CinemaLoading == true;
        var ending = pose.Selected?.Sequence?.Ending;
        bool offer = full || ending != null && track != null && EndingLocation.Available(ending);
        bool ready = track != null && !loadingSet;
        var state = new Transport(stage, ending, players, full, loadingSet, offer, ready,
            track?.Running == true, track?.Loop == true, track?.Duration ?? 0);
        if (transport != state)
        {
            transport = state;
            lastPosition = lastTenth = -1;
            countSelect.gameObject.SetActive(offer && !full);
            if (offer && !full)
            {
                countSelect.interactable = ending.Players.Length > 1;
                Caption(countSelect).text = T("pose.players") + " " + ending.PlayerCount(players);
            }
            cinema.gameObject.SetActive(offer);
            refresh.gameObject.SetActive(!offer);
            Caption(cinema).text = full ? T("pose.return") : T("pose.cinema") +
                (offer ? $" ×{ending.PlayerCount(players)}" : "");
            backdrop.gameObject.SetActive(full);
            screen.enabled = full && !loadingSet;
            screen.texture = full ? portrait.texture : null;
            loadingScene.enabled = loadingSet;
            play.gameObject.SetActive(ready);
            loop.gameObject.SetActive(ready);
            timeline.gameObject.SetActive(ready);
            time.gameObject.SetActive(ready);
            if (!ready) return;
            Caption(play).text = T(track.Running ? "pose.pause" : "pose.play");
            Mark(loop, track.Loop);
        }
        if (!ready || track.Position == lastPosition) return;
        lastPosition = track.Position;
        timeline.SetValueWithoutNotify(track.Position / track.Duration);
        int tenth = (int)Math.Round(track.Position * 10d);
        if (lastTenth == tenth) return;
        lastTenth = tenth;
        time.text = $"{track.Position:0.0} / {track.Duration:0.0} s";
    }

    private void Fit()
    {
        var rect = context.Root.rect;
        float scale = Math.Min((rect.width - 24) / Width, (rect.height - 54) / Height);
        if (scale <= 0 || scale == panelScale) return;
        panelScale = scale;
        panel.localScale = Vector3.one * scale;
        panel.anchoredPosition = new Vector2(0, 20);
    }

    private void Panel(float x, float y, float w, float h)
    {
        var image = Element(panel, "Shade", x, y, w, h).gameObject.AddComponent<Image>();
        image.color = new Color(.042f, .032f, .025f, .61f);
        image.raycastTarget = false;
    }

    private Text TextAt(string value, float x, float y, float w, float h, int size,
        TextAnchor align = TextAnchor.MiddleCenter) => Label(style, panel, value, x, y, w, h, size, align);

    private Button ButtonAt(string title, float x, float y, float w, float h, Action action)
    {
        var button = context.AddButton(panel, title, action);
        var rect = button.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(w, h);
        button.navigation = Navigation.defaultNavigation;
        var caption = Caption(button);
        caption.rectTransform.anchorMin = Vector2.zero;
        caption.rectTransform.anchorMax = Vector2.one;
        caption.rectTransform.pivot = new Vector2(.5f, .5f);
        caption.rectTransform.anchoredPosition = Vector2.zero;
        caption.rectTransform.sizeDelta = new Vector2(-8, 0);
        caption.alignment = TextAnchor.MiddleCenter;
        caption.resizeTextForBestFit = true;
        caption.resizeTextMinSize = 9;
        caption.resizeTextMaxSize = 17;
        return button;
    }

    private void Category(Target value)
    {
        category = value;
        targets = value == Target.Player ? [value] :
            [value, .. MonsterOutfits.Individuals.Where(t => MonsterOutfits.Category(t) == value)];
        for (int i = 0; i < tabs.Length; i++) Mark(tabs[i], Categories[i] == value);
        string key = value switch
        {
            Target.Player => "role.player", Target.Boss => "role.boss",
            Target.Demon => "role.minion", _ => "role.offering"
        };
        for (int i = 0; i < slots.Length; i++)
        {
            slots[i].gameObject.SetActive(value != Target.Player && i < targets.Length);
            if (i < targets.Length) Caption(slots[i]).text = T(i == 0 ? key : "monster." + targets[i]);
        }
        if (value == Target.Player) mapIndex = 0;
        Map(0);
        Select(value);
    }

    private void Choose(PreviewSequence sequence, int seat)
    {
        pose.Choose(sequence, seat, showPartner);
        SetPose();
    }

    private void Map(int delta)
    {
        bool player = category == Target.Player;
        mapPrev.gameObject.SetActive(player);
        mapName.gameObject.SetActive(player);
        mapNext.gameObject.SetActive(player);
        var maps = PreviewSequence.Maps;
        mapIndex = (mapIndex + delta + maps.Length) % maps.Length;
        Caption(mapName).text = T("monster." + maps[mapIndex]);
        sequences = PreviewSequence.For(maps[mapIndex]);
        for (int i = 0; i < scenes.Length; i++)
        {
            scenes[i].gameObject.SetActive(player && i < sequences.Length);
            if (!player || i >= sequences.Length) continue;
            var seq = sequences[i];
            int number = sequences.Take(i + 1).Count(s => s.Scene == seq.Scene);
            string suffix = sequences.Count(s => s.Scene == seq.Scene) > 1 ? " " + number : "";
            Caption(scenes[i]).text = T("pose." + seq.Scene.ToString().ToLowerInvariant()) + suffix;
        }
        if (delta != 0) { pose.Stand(); SetPose(); }
    }

    private static void Mark(Button button, bool chosen)
    {
        Caption(button).color = chosen ? Warm : Color.white;
        Caption(button).fontStyle = chosen ? FontStyle.Bold : FontStyle.Normal;
    }

    private void Select(Target slot)
    {
        if (stockPreview)
        {
            stage?.Dispose();
            stage = null;
            stockPreview = false;
        }
        pose = new PoseChoice(slot);
        catalog = session.Catalog;
        draft = new ModelSelection(catalog, slot, slot == Target.Player ? Plugin.Selection.Value : session.SelectedId(slot));
        SetPose();
        for (int i = 0; i < targets.Length; i++) Mark(slots[i], targets[i] == slot);
        follow.gameObject.SetActive(draft.Individual);
        Move(0);
        Preview();
    }

    private void SetPose()
    {
        // Never reveal a different character's movement just by changing slots.
        var profile = draft.PreviewPose(pose.Selected);
        if (stockPreview && profile != null) failed = false;
        if (stockPreview && profile == null)
        {
            stage?.Dispose();
            stage = null;
        }
        else stage?.SetPose(profile);
        UpdateMode();
    }

    private void UpdateMode()
    {
        bool active = pose.Selected != null && stage?.MotionFailed != true;
        for (int i = 0; i < viewControls.Count; i++)
        {
            var rect = viewControls[i].GetComponent<RectTransform>();
            rect.anchoredPosition = new Vector2(active ? 202 + i * 36 : 269 + i * 54, -409);
            rect.sizeDelta = new Vector2(active ? 34 : 48, 30);
        }
        Mark(stand, !active);
        Mark(idle, active && pose.Selected?.Scene == PreviewScene.Idle);
        var selected = active ? pose.Selected?.Sequence : null;
        for (int i = 0; i < sequences.Length; i++) Mark(scenes[i], selected == sequences[i]);
        seatSelect.gameObject.SetActive(selected?.Seats > 1);
        if (selected?.Seats > 1) Caption(seatSelect).text = T("pose.seat") + " " + (pose.Selected.Value.Seat + 1);
        partner.gameObject.SetActive(selected?.Paired == true);
        Mark(partner, showPartner);
        portrait.rectTransform.sizeDelta = active ? new Vector2(210, 280) : new Vector2(237, 316);
        portrait.rectTransform.anchoredPosition = new Vector2(active ? 270 : 256, -89);
        Caption(idle).text = active && pose.Multiple ? T("monster." + pose.Selected.Value.Slot) : T("pose.idle");
        prevIdle.gameObject.SetActive(active && pose.Multiple);
        nextIdle.gameObject.SetActive(active && pose.Multiple);
    }

    private void Move(int step)
    {
        draft.Move(step);
        for (int i = 0; i < cards.Length; i++) cards[i].Show(draft.Card(i));
        pagination.text = $"{draft.Page + 1} / {draft.Pages}";
        previous.interactable = draft.Page > 0;
        next.interactable = draft.Page + 1 < draft.Pages;
        MarkCards();
    }

    private void MarkCards()
    {
        foreach (var card in cards) card.Mark(draft.Choice, Current);
        Mark(stock, draft.Original);
        Mark(follow, draft.Following);
    }

    private void Preview()
    {
        MarkCards();
        string inherited = draft.Individual ? session.SelectedId(category) : "";
        string id = draft.Effective(inherited);
        stockPreview = draft.UsesStock(inherited);
        var entry = catalog.Find(id);
        missing = id.Length != 0 && entry == null;
        string title = entry?.Info.Name ?? T(id.Length == 0 ? "model.original" : "model.missing");
        name.text = draft.Following ? Strings.Get("model.follow", title) : title;
        author.text = entry?.Info.Author ?? "";
        placeholder.text = entry != null ? "" : title;
        if (entry == desired && !failed && (entry != null || stage == null)) return;
        controls = null;
        apply.interactable = false;
        desired = entry;
        failed = false;
        stage?.Dispose();
        stage = null;
    }

    public void Tick()
    {
        if (disposed) return;
        Fit();
        if (!draft.Matches(session.Catalog, Current)) Select(draft.Slot);
        try
        {
            // At most one parse at a time. A stale result never becomes the preview.
            if (pending is { IsCompleted: true } job)
            {
                pending = null;
                if (loading == desired)
                {
                    stage = new PreviewStage(portrait, job.GetAwaiter().GetResult());
                    if (pose.Selected != null) SetPose();
                }
                else _ = job.Exception;
            }
            if (!failed && desired != null && stage == null && pending == null && !session.Busy)
            {
                loading = desired;
                pending = Task.Run(loading.Load);
            }
            if (stockPreview && draft.PreviewPose(pose.Selected) != null && stage == null && !failed)
            {
                stage = new PreviewStage(portrait, null);
                SetPose();
            }
            stage?.Tick();
        }
        catch (Exception e)
        {
            failed = true;
            stage?.Dispose();
            stage = null;
            Plugin.Logger.LogWarning("[Preview] " + e);
        }
        if ((stage?.MotionFailed == true || failed && stockPreview) && pose.Selected != null)
        {
            pose.Stand();
            UpdateMode();
        }
        UpdatePlayback();
        var state = new Controls(draft, draft.Choice, desired, stage, session.Busy, session.Busy ? session.Status : null,
            failed, missing, stockPreview, stage?.Preparing == true, stage?.MotionFailed == true,
            stage?.CinemaFailed == true, portrait.enabled, pose.Selected);
        if (controls == state) return;
        controls = state;
        bool modelPending = !failed && desired != null && stage == null;
        loadingShade.enabled = loadingLabel.enabled = modelPending || state.Preparing;
        if (modelPending) loadingLabel.text = Strings.Get("status.load", desired.Info.Name);
        else if (state.Preparing)
        {
            var label = pose.Selected is { } profile ? T("pose." + profile.Scene.ToString().ToLowerInvariant()) : T("pose.standing");
            loadingLabel.text = Strings.Get("status.load", label);
        }
        seatSelect.interactable = partner.interactable = stockPreview || stage != null && desired != null;
        foreach (var button in scenes) button.interactable = stockPreview || stage != null && desired != null;
        placeholder.enabled = !state.Portrait && !loadingLabel.enabled;
        stand.interactable = idle.interactable = prevIdle.interactable = nextIdle.interactable = stage != null || stockPreview;
        foreach (var button in viewControls) button.interactable = stage != null;
        refresh.interactable = !session.Busy;
        apply.interactable = draft.CanApply(session.Catalog, Current, session.Busy, stage != null);
        status.text = stage?.CinemaFailed == true ? T("pose.error") : session.Busy ? session.Status : failed ? T("status.readError") :
            desired != null && stage == null ? Strings.Get("status.load", desired.Info.Name) :
            stage?.Preparing == true ? T("status.loading") :
            stage?.MotionFailed == true ? T("pose.error") :
            missing ? T("model.missing") : catalog.Models.Count == 0 ? T("model.empty") :
            draft.Choice == Current ? T("action.equipped") :
            Strings.Get("model.count", catalog.Models.Count, catalog.Issues.Count);
    }

    private void Apply()
    {
        if (!draft.CanApply(session.Catalog, Current, session.Busy, stage != null)) return;
        if (draft.Slot != Target.Player) session.SetMonster(draft.Slot, draft.Choice);
        else if (draft.Original) session.Clear();
        else
        {
            try { stage.Equip(session, desired.Info); }
            catch (Exception error)
            {
                stage.Dispose();
                stage = null;
                failed = true;
                Plugin.Logger.LogError(error);
                return;
            }
        }
        if (!session.Busy) Select(draft.Slot);
    }

    public void Dispose()
    {
        session.WardrobeOpen = false;
        disposed = true;
        stage?.Dispose();
        foreach (var card in cards) card?.Dispose();
        if (pending != null)
            _ = pending.ContinueWith(task => { _ = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
    }

    private sealed class Card : IDisposable
    {
        private readonly Button button;
        private readonly RawImage picture;
        private readonly GameObject selected, worn;
        private readonly Text caption;
        private Texture2D texture;
        private Entry entry;

        public Card(Button button, Text style, Transform template)
        {
            this.button = button;
            var cell = button.transform;
            var background = Element(cell, "Tile", 1, 1, 82, 82).gameObject.AddComponent<Image>();
            background.color = new Color(.14f, .12f, .1f, .96f);
            background.raycastTarget = false;
            button.targetGraphic = background;
            picture = Element(cell, "Portrait", 3, 3, 78, 78).gameObject.AddComponent<RawImage>();
            picture.raycastTarget = false;
            GameObject Decorate(string part, float x, float y, float w, float h, Color tint)
            {
                if (part != "Caption" && template && template.Find(part) is { } original && original.GetComponent<Image>())
                {
                    var obj = Object.Instantiate(original.gameObject, cell, false);
                    obj.GetComponent<Image>().raycastTarget = false;
                    return obj;
                }
                var image = Element(cell, part, x, y, w, h).gameObject.AddComponent<Image>();
                image.color = tint;
                image.raycastTarget = false;
                return image.gameObject;
            }
            if (template) Decorate("Vignette", 0, 0, 84, 84, Color.clear);
            Decorate("Caption", 2, 62, 80, 20, new Color(0, 0, 0, .78f));
            caption = Label(style, cell, "", 4, 62, 76, 20, 11);
            Decorate("Outline", 1, 1, 82, 1, new Color(.6f, .55f, .45f, .6f));
            selected = Decorate("Selection", 1, 80, 82, 3, Warm);
            worn = Decorate("Owned", 70, 4, 10, 10, new Color(.6f, .8f, .48f, 1));
        }

        public void Mark(string choice, string current)
        {
            selected.SetActive(entry != null && entry.ModelId == choice);
            worn.SetActive(entry != null && entry.ModelId == current);
        }

        public void Show(Entry value)
        {
            button.gameObject.SetActive(value != null);
            if (value == entry) return;
            Dispose();
            entry = value;
            picture.enabled = false;
            if (entry == null) return;
            caption.text = entry.Info.Name;
            if (entry.Info.Portrait == null) return;
            try
            {
                texture = ModelAssets.MakeTexture(entry.Info.Portrait);
                float scale = 78f / Math.Max(texture.width, texture.height);
                var size = new Vector2(texture.width * scale, texture.height * scale);
                picture.rectTransform.sizeDelta = size;
                picture.rectTransform.anchoredPosition = new Vector2(42 - size.x / 2, size.y / 2 - 42);
                picture.texture = texture;
                picture.enabled = true;
            }
            catch (Exception e) { Plugin.Logger.LogWarning(e.Message); }
        }

        public void Dispose()
        {
            if (picture) picture.texture = null;
            if (texture) Object.Destroy(texture);
            texture = null;
        }
    }
}
