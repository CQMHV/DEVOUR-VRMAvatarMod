// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Rendering;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Menu = Horror.Menu;
using Object = UnityEngine.Object;
using Text = UnityEngine.UI.Text;

namespace Devour.VRMAvatarMod.UI;

internal sealed partial class Appearance(Session session) : IDisposable
{
    private enum Target { Player, Boss, Demon }
    private Target target;
    private Button policyButton;
    private Text policyLabel, targetLabel, depthLabel;
    private string ActiveId => target switch
    {
        Target.Boss => Plugin.Boss.Value,
        Target.Demon => Plugin.Demon.Value,
        _ => session.Active
    };

    private void CycleTarget()
    {
        target = target switch { Target.Player => Target.Boss, Target.Boss => Target.Demon, _ => Target.Player };
        Choose(catalog.Find(ActiveId) ?? catalog.Models.FirstOrDefault());
    }

    private void SetMonster(string id)
    {
        if (target == Target.Boss) Plugin.Boss.Value = id;
        else if (target == Target.Demon) Plugin.Demon.Value = id;
        dirty = true;
    }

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
    private string error;
    private bool dirty;
    private string lastActive;
    private string summary;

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
        error = "载入失败，请查看日志";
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
        if (!tab) Mount();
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

        depthLabel.text = Plugin.DepthFix.Value ? "深度修复 · 开" : "深度修复 · 关";
        bool monster = target != Target.Player;
        targetLabel.text = target switch { Target.Boss => "对象 · 主怪 >", Target.Demon => "对象 · 小怪 >", _ => "对象 · 玩家 >" };
        policyButton.gameObject.SetActive(session.Monsters.Guest);
        policyLabel.text = session.Monsters.Personal ? "本局用我的" : "跟随房主";
        bool worn = selected != null && ActiveId == selected.ModelId;
        equip.interactable = !worn && !session.Busy && preview != null && (monster || trial != null);
        clear.interactable = !session.Busy && !string.IsNullOrEmpty(ActiveId);
        refresh.interactable = !session.Busy && pending == null;
        equipLabel.text = monster ? (worn ? "已设置" : "设置") : (worn ? "已穿戴" : "穿戴");
        string hint = !monster ? summary : session.Monsters.Guest && !session.Monsters.Personal
            ? "保存个人设置 · F6 本局改用我的" : "仅替换人形怪物 · 使用玩家骨架预览";
        status.text = error ?? (session.Busy ? session.Status : pending != null ? "正在加载…" : hint);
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
        target = Target.Player;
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
        summary = catalog.Models.Count == 0 ? "请将 VRM 1.0 文件放入 Models 目录" :
            $"本地模型  {catalog.Models.Count}     异常  {catalog.Issues.Count}";
        foreach (var entry in catalog.Models) Card(entry);
        grid.anchoredPosition = Vector2.zero;
        Choose(catalog.Find(ActiveId) ?? catalog.Models.FirstOrDefault());
    }

    private void Choose(Entry item)
    {
        DropPreview();
        selected = item;
        dirty = true;
        error = null;
        title.text = item?.Info.Name ?? "VRM";
        author.text = item?.Info.Author ?? "本地模型";
        if (item != null && item.ModelId != session.Active) pending = Task.Run(item.Load);
    }

    public void Animate()
    {
        if (!open || !menu) return;
        try { ShowPreview(); }
        catch (Exception ex) { Fail(ex); }
    }

    private void ShowPreview()
    {
        if (error != null || selected == null || pending != null) return;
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
        if (target != Target.Player)
        {
            SetMonster(selected.ModelId);
            return;
        }
        if (trial == null) return;
        var transfer = trial;
        trial = null;
        session.Wear(selected.Info, transfer);
    }

    private void DropPreview()
    {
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
