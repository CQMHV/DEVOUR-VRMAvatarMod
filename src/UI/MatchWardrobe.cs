// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Text = UnityEngine.UI.Text;
using static Devour.VRMAvatarMod.UI.Appearance;

namespace Devour.VRMAvatarMod.UI;

internal sealed class MatchWardrobe(Session session) : IDisposable
{
    private readonly MatchSelection choice = new();
    private GameUI ui;
    private RectTransform panel;
    private Text style, name, status, policy;
    private Button apply, follow, refresh;
    private bool failed;

    private string Current => session.SelectedId(choice.Target);

    private bool Open => ui && ui.menuIsOpen && ui.menuCanvasGroup &&
        ui.menuCanvasGroup.isActiveAndEnabled && ui.menuCanvasGroup.blocksRaycasts &&
        ui.menuCanvasGroup.interactable && ui.menuCanvasGroup.alpha > .5f &&
        ui.menuResumeButton && ui.menuResumeButton.isActiveAndEnabled && ui.menuResumeButton.IsInteractable();

    public void Update(Survival director)
    {
        var next = director ? director.gameUI : null;
        if (ui != next)
        {
            Dispose();
            ui = next;
            failed = false;
        }
        if (failed) return;
        if (!Open)
        {
            if (panel && panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
            return;
        }
        if (!panel) Mount();
        if (!panel.gameObject.activeSelf)
        {
            Select(Target.Player);
            panel.gameObject.SetActive(true);
        }
        // The native menu occupies the middle 256 units, with players on the left.
        float scale = Mathf.Clamp((ui.uiCanvasRT.rect.width * .5f - 160) / 360, .1f, 1);
        panel.localScale = Vector3.one * scale;
        if (!choice.Matches(session.Catalog, Current)) Select(choice.Target);
        var monsters = session.Monsters;
        bool guest = choice.Target != Target.Player && monsters.Guest;
        follow.gameObject.SetActive(guest);
        policy.text = monsters.Personal ? "本局用我的" : "跟随房主";
        int count = session.Catalog.Models.Count;
        name.text = $"{choice.Index}/{count}   {choice.Selected?.Info.Name ?? "原版"}";
        string target = choice.Target switch { Target.Boss => "主怪", Target.Demon => "小怪", _ => "玩家" };
        string current = Current.Length == 0 ? "原版" : session.Catalog.Find(Current)?.Info.Name ?? "模型缺失";
        status.text = session.Busy || (session.IsError && choice.Target == Target.Player) ? session.Status :
            $"{target} · 我的设置：{current}" + (guest && !monsters.Personal ? "（房主优先）" : "");
        apply.interactable = choice.CanApply(session.Catalog, Current, session.Busy);
        refresh.interactable = !session.Busy;
    }

    private void Select(Target target) => choice.Reset(target, session.Catalog, session.SelectedId(target));

    private void Apply()
    {
        if (!choice.CanApply(session.Catalog, Current, session.Busy)) return;
        var entry = choice.Selected;
        switch (choice.Target)
        {
            case Target.Player:
                if (entry == null) session.Clear();
                else session.Select(entry);
                break;
            case Target.Boss: Plugin.Boss.Value = entry?.ModelId ?? ""; break;
            case Target.Demon: Plugin.Demon.Value = entry?.ModelId ?? ""; break;
        }
    }

    private Button Control(string caption, int x, int y, int width, Action action)
    {
        var rect = Element(panel, caption, x, y, width, 36);
        var image = rect.gameObject.AddComponent<Image>();
        image.color = new Color(.28f, .22f, .2f, 1);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener((UnityAction)(Action)(() =>
        {
            if (!Open || !panel || !panel.gameObject.activeInHierarchy) return;
            try { action(); }
            catch (Exception e) { Plugin.Logger.LogError(e); }
        }));
        Label(style, rect, caption, 3, 0, width - 6, 36, 18).color = Color.white;
        return button;
    }

    private void Mount()
    {
        style = ui.gamePausedText;
        if (!style) throw new InvalidOperationException("Missing pause menu text.");
        panel = Element(ui.menuCanvasGroup.transform, "VRM", 0, 0, 360, 192);
        panel.gameObject.SetActive(false);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1, .5f);
        panel.anchoredPosition = new Vector2(-16, 0);
        panel.gameObject.AddComponent<Image>().color = new Color(.055f, .045f, .045f, .95f);
        Label(style, panel, "VRM", 12, 12, 66, 36, 20).color = Color.white;
        Control("玩家", 84, 12, 84, () => Select(Target.Player));
        Control("主怪", 174, 12, 84, () => Select(Target.Boss));
        Control("小怪", 264, 12, 84, () => Select(Target.Demon));
        Control("<", 12, 56, 40, () => choice.Step(-1));
        name = Label(style, panel, "", 56, 56, 248, 36, 20);
        name.color = Color.white;
        Control(">", 308, 56, 40, () => choice.Step(1));
        status = Label(style, panel, "", 12, 96, 336, 40, 16);
        status.color = new Color(1, .85f, .7f);
        refresh = Control("刷新", 12, 144, 78, session.Refresh);
        follow = Control("跟随房主", 96, 144, 140, session.Monsters.Toggle);
        policy = follow.GetComponentInChildren<Text>(true);
        apply = Control("应用", 242, 144, 106, Apply);
    }

    public void Dispose()
    {
        failed = true;
        if (panel) Object.Destroy(panel.gameObject);
        panel = null;
    }
}
