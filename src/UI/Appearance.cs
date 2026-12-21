// SPDX-License-Identifier: AGPL-3.0-only
using Devour.LocalizationAPI;
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Multiplayer;
using Devour.VRMAvatarMod.Rendering;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Menu = Horror.Menu;
using Object = UnityEngine.Object;
using Text = UnityEngine.UI.Text;

namespace Devour.VRMAvatarMod.UI;

internal sealed partial class Appearance(Session session) : IDisposable
{
    private Text depthLabel;
    private string ActiveId => session.Active;

    private Menu menu;
    private Button tab, equip, clear, refresh;
    private Text tabLabel, title, author, status, equipLabel;
    private RectTransform grid, details, footer;
    private readonly List<(Button Button, UnityAction Handle)> hooks = new();
    private readonly List<(Entry Model, GameObject Border, GameObject Check)> cards = new();
    private readonly List<Texture2D> textures = new();
    private RectTransform original;
    private Catalog catalog;
    private bool open;
    private float nextSearch;
    private Task<Model> pending;
    private Entry selected;
    private ModelAssets trial;
    private Animator rig;
    private AvatarView preview;
    private bool previewFailed;
    private int languageRevision = -1;
    private bool dirty;
    private string lastActive;
    private LocalizedText summary;

    private void Listen(Button button, Action action)
    {
        var handle = Wrap(action);
        hooks.Add((button, handle));
        button.onClick.AddListener(handle);
    }

    private UnityAction Wrap(Action action) => (UnityAction)(Action)(() =>
    {
        try { action(); }
        catch (Exception ex) { Fail(ex); }
    });

    private void Fail(Exception ex)
    {
        Plugin.Logger.LogError(ex);
        previewFailed = true;
        DropPreview();
    }

    public void Update()
    {
        if (!menu || !menu.lobbyOutfitTabs)
        {
            if (Time.unscaledTime < nextSearch) return;
            nextSearch = Time.unscaledTime + 1;
            Dispose();
            menu = Object.FindObjectOfType<Menu>();
            return;
        }
        if (!menu.lobbyOutfitTabs.activeInHierarchy || !menu.outfitPreviewLoader ||
            !menu.outfitPreviewLoader.isVisible || !menu.lobbyOutfitCanvasGroup.blocksRaycasts)
        {
            Close();
            return;
        }
        if (LocalizationApi.CurrentLanguage == null) return;
        if (!tab)
        {
            Mount();
            languageRevision = -1;
        }
        if (languageRevision != LocalizationApi.Revision)
        {
            Strings.RefreshFont(menu.outfitTitle, tab.transform, details, grid, footer);
            clear.GetComponentInChildren<Text>(true).text = Strings.Get("action.restore");
            refresh.GetComponentInChildren<Text>(true).text = Strings.Get("action.refresh");
            author.text = selected?.Info.Author ?? Strings.Get("model.local");
            languageRevision = LocalizationApi.Revision;
        }
        if (!open)
        {
            ObserveClothes();
            return;
        }
        if (!menu.outfitViewScrollRect.transform.parent.GetComponent<CanvasGroup>().blocksRaycasts)
        {
            Close();
            return;
        }
        if (catalog != session.Catalog) Populate();
        if (pending is { IsCompleted: true } ready)
        {
            pending = null;
            try { trial = new ModelAssets(ready.GetAwaiter().GetResult()); }
            catch (Exception ex) { Fail(ex); }
        }

        depthLabel.text = Strings.Get(Plugin.DepthFix.Value ? "depth.on" : "depth.off");
        bool worn = selected != null && ActiveId == selected.ModelId;
        equip.interactable = !worn && !session.Busy && preview != null && trial != null;
        clear.interactable = !session.Busy && !string.IsNullOrEmpty(ActiveId);
        refresh.interactable = !session.Busy && pending == null;
        equipLabel.text = Strings.Get(worn ? "action.equipped" : "action.equip");
        string hint = summary.Value;
        status.text = previewFailed ? Strings.Get("status.readError") :
            session.Busy ? session.Status : pending != null ? Strings.Get("status.loading") : hint;
        if (!dirty && lastActive == ActiveId) return;
        dirty = false;
        lastActive = ActiveId;
        foreach (var (item, border, check) in cards)
        {
            if (border.activeSelf != (item == selected)) border.SetActive(item == selected);
            bool active = item.ModelId == ActiveId;
            if (check.activeSelf != active) check.SetActive(active);
        }
    }

    // Observe only the game's own selection check after its click handler has accepted the outfit.
    private float nextObserve;
    private void ObserveClothes()
    {
        if (Time.unscaledTime < nextObserve) return;
        nextObserve = Time.unscaledTime + .5f;
        hooks.RemoveAll(h => !h.Button);
        foreach (var item in menu.outfitViewScrollRect.content.GetComponentsInChildren<UIOutfitSelectionType>(true))
        {
            var button = item.button;
            if (!button || hooks.Any(h => h.Button == button)) continue;
            Listen(button, () =>
            {
                if (!open && item && item.selection && item.selection.activeSelf &&
                    Plugin.Selection.Value.Length != 0) session.Clear();
            });
        }
    }

    private void Open()
    {
        if (open) return;
        if (!menu.outfitViewScrollRect.transform.parent.GetComponent<CanvasGroup>().blocksRaycasts)
            menu.OnLobbyOutfitTabClick();
        var scroll = menu.outfitViewScrollRect;
        original = scroll.content;
        savedScroll = scroll.verticalNormalizedPosition;
        open = true;
        original.gameObject.SetActive(false);
        scroll.StopMovement();
        scroll.content = grid;
        grid.gameObject.SetActive(true);
        menu.outfitTitle.transform.parent.gameObject.SetActive(false);
        menu.robeViewTooltip.gameObject.SetActive(false);
        details.gameObject.SetActive(true);
        footer.gameObject.SetActive(true);
        MarkTab(true);
        Populate();
    }

    private float savedScroll;
    private void Close()
    {
        if (!open) return;
        open = false;
        DropPreview();
        RemoveCards();
        if (!menu || !tab) return;
        var scroll = menu.outfitViewScrollRect;
        if (scroll && original)
        {
            scroll.StopMovement();
            scroll.content = original;
            original.gameObject.SetActive(true);
            scroll.verticalNormalizedPosition = savedScroll;
        }
        grid.gameObject.SetActive(false);
        details.gameObject.SetActive(false);
        footer.gameObject.SetActive(false);
        menu.outfitTitle.transform.parent.gameObject.SetActive(true);
        menu.robeViewTooltip.gameObject.SetActive(true);
        MarkTab(false);
    }

    private void Populate()
    {
        DropPreview();
        RemoveCards();
        catalog = session.Catalog;
        summary = catalog.Models.Count == 0 ? Strings.Catalog["model.empty"] :
            Strings.Catalog.Bind("model.count", catalog.Models.Count, catalog.Issues.Count);
        foreach (var entry in catalog.Models) Card(entry);
        grid.anchoredPosition = Vector2.zero;
        Choose(catalog.Find(ActiveId) ?? catalog.Models.FirstOrDefault());
    }

    private void Choose(Entry item)
    {
        DropPreview();
        selected = item;
        dirty = true;
        previewFailed = false;
        title.text = item?.Info.Name ?? "VRM";
        author.text = item?.Info.Author ?? Strings.Get("model.local");
        if (item != null && item.ModelId != session.Active) pending = Task.Run(item.Load);
    }

    private static bool OnControl(Vector2 mouse)
    {
        var events = EventSystem.current;
        if (!events) return false;
        var pointer = new PointerEventData(events) { position = mouse };
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        events.RaycastAll(pointer, hits);
        for (int i = 0; i < hits.Count; i++)
        {
            var obj = hits[i].gameObject;
            if (obj && (obj.GetComponentInParent<Selectable>() || obj.GetComponentInParent<ScrollRect>())) return true;
        }
        return false;
    }

    private readonly SpringPointer pointer = new();
    public void ClearPointer() => pointer.Clear();

    internal void Interact(List<AvatarView> views, bool wardrobe, AvatarProtocol room)
    {
        if (wardrobe || !menu)
        {
            pointer.Clear();
            return;
        }
        var loader = menu.outfitPreviewLoader;
        Camera camera = null;
        if (open && loader && loader.isVisible)
        {
            camera = loader.outfitCamera;
            pointer.Add(preview?.InteractiveSprings);
        }
        else if (views.Count != 0 && menu.mainCamera && menu.lobbyCanvasGroup && menu.lobbyCanvasGroup.blocksRaycasts &&
                 (!loader || !loader.isVisible) && (!menu.optionsCanvasGroup || !menu.optionsCanvasGroup.blocksRaycasts))
        {
            camera = menu.mainCamera.GetComponent<Camera>();
            foreach (var view in views) pointer.Add(view.InteractiveSprings);
        }
        if (!camera || !camera.isActiveAndEnabled || camera.stereoEnabled)
        {
            pointer.Clear();
            return;
        }
        bool blocked = Input.GetMouseButtonDown(0) && OnControl(Input.mousePosition);
        if (pointer.Tick(camera, camera.pixelRect, blocked, open ? null : room) && open && loader && loader.objectRotator)
            loader.objectRotator.isRotating = false;
        pointer.Apply();
    }

    public void Animate()
    {
        if (!open || !menu) return;
        try { ShowPreview(); }
        catch (Exception ex) { Fail(ex); }
    }

    private void ShowPreview()
    {
        if (previewFailed || selected == null || pending != null) return;
        var model = trial ?? (selected.ModelId == session.Active ? session.Current : null);
        if (model == null) return;
        if (!rig || !rig.isActiveAndEnabled)
        {
            preview?.Dispose();
            preview = null;
            var rotator = menu.outfitPreviewLoader.objectRotator;
            if (!rotator) return;
            rig = rotator.GetComponentInChildren<Animator>();
        }
        if (!rig || !rig.isHuman) return;
        if (preview == null)
        {
            var skins = rig.GetComponentsInChildren<SkinnedMeshRenderer>();
            if (skins.Length == 0) return;
            preview = new AvatarView(rig, skins, model);
        }
        preview.Animate(true);
    }

    private void Equip()
    {
        if (preview == null || session.Busy || selected == null) return;
        if (trial == null) return;
        var transfer = trial;
        trial = null;
        session.Wear(selected.Info, transfer);
    }

    private void DropPreview()
    {
        pointer.Clear();
        pending = null;
        preview?.Dispose();
        preview = null;
        rig = null;
        trial?.Dispose();
        trial = null;
    }

    public void Dispose()
    {
        Close();
        pointer.Clear();
        foreach (var (button, handler) in hooks)
            if (button) button.onClick.RemoveListener(handler);
        hooks.Clear();
        if (tab) Object.Destroy(tab.gameObject);
        if (grid) Object.Destroy(grid.gameObject);
        if (details) Object.Destroy(details.gameObject);
        if (footer) Object.Destroy(footer.gameObject);
        menu = null;
    }
}
