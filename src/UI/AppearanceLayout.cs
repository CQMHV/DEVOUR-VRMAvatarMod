// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Rendering;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Text = UnityEngine.UI.Text;

namespace Devour.VRMAvatarMod.UI;

internal sealed partial class Appearance
{
    internal static RectTransform Element(Transform parent, string name, float x, float y, float w, float h)
    {
        var rect = new GameObject(name, Il2CppType.Of<RectTransform>()).GetComponent<RectTransform>();
        rect.gameObject.layer = parent.gameObject.layer;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x, -y);
        return rect;
    }

    private Text Label(Transform parent, string value, float x, float y, float w, float h, int size,
        TextAnchor alignment = TextAnchor.MiddleLeft) =>
        Label(menu.outfitTitle, parent, value, x, y, w, h, size, alignment);

    internal static Text Label(Text style, Transform parent, string value, float x, float y, float w, float h, int size,
        TextAnchor alignment = TextAnchor.MiddleCenter)
    {
        var label = Element(parent, "Label", x, y, w, h).gameObject.AddComponent<Text>();
        label.font = style.font;
        label.color = style.color;
        label.fontSize = size;
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = Math.Min(size, 8);
        label.resizeTextMaxSize = size;
        label.supportRichText = false;
        label.raycastTarget = false;
        label.alignment = alignment;
        label.text = value;
        return label;
    }

    private Button Control(RectTransform rect, Button style, Action click)
    {
        var image = rect.gameObject.AddComponent<Image>();
        var background = style.GetComponent<Image>();
        image.sprite = background.sprite;
        image.type = Image.Type.Simple;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.colors = style.colors;
        button.onClick.AddListener(Wrap(click));
        return button;
    }

    private Button ActionButton(string name, float x, float width, Action action)
    {
        var rect = Element(footer, name, x, 7, width, 24);
        var button = Control(rect, menu.outfitButton, action);
        Label(rect, name, 0, 0, width, 24, 11, TextAnchor.MiddleCenter);
        return button;
    }

    private void Mount()
    {
        var tabs = menu.lobbyOutfitTabs.transform;
        var slot = Element(tabs, "VRM", 0, 0, 30, 30);
        slot.SetSiblingIndex(menu.lobbyEmotesTab.transform.GetSiblingIndex() + 1);
        tab = Control(slot, menu.lobbyOutfitTab, Open);
        tabLabel = Label(slot, "VRM", 1, 0, 28, 30, 9, TextAnchor.MiddleCenter);
        tabLabel.fontStyle = FontStyle.Bold;
        MarkTab(false);
        foreach (var button in new[] { menu.lobbyOutfitTab, menu.lobbyFlashlightTab,
                     menu.lobbyPetsTab, menu.lobbyEmotesTab, menu.outfitBackButton })
            Listen(button, Close);

        var scroll = menu.outfitViewScrollRect;
        grid = Element(scroll.content.parent, "VRM Models", 0, 0, 0, 0);
        grid.gameObject.SetActive(false);
        grid.anchorMax = Vector2.one;
        grid.pivot = scroll.content.pivot;
        var source = scroll.content.GetComponent<GridLayoutGroup>();
        var layout = grid.gameObject.AddComponent<GridLayoutGroup>();
        layout.cellSize = source.cellSize;
        layout.spacing = source.spacing;
        layout.padding = source.padding;
        layout.constraint = source.constraint;
        layout.constraintCount = source.constraintCount;
        layout.childAlignment = source.childAlignment;
        grid.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var stock = menu.outfitTitle.transform.parent.GetComponent<RectTransform>();
        details = Element(stock.parent, "VRM Details", 30, 15, 300, 85);
        details.gameObject.SetActive(false);
        title = Label(details, "", 0, 0, 151, 35, 23);
        var slotRect = Element(details, "Target", 157, 3, 83, 25);
        Control(slotRect, menu.outfitButton, CycleTarget);
        targetLabel = Label(slotRect, "", 0, 0, 83, 25, 11, TextAnchor.MiddleCenter);
        var policyRect = Element(details, "Monster policy", 157, 35, 83, 24);
        policyButton = Control(policyRect, menu.outfitButton, session.Monsters.Toggle);
        policyLabel = Label(policyRect, "", 0, 0, 83, 24, 10, TextAnchor.MiddleCenter);
        title.color = menu.outfitCharacterNameLabel.color;
        author = Label(details, "", 0, 35, 155, 24, 14);
        status = Label(details, "", 0, 62, 240, 20, 11);
        footer = Element(scroll.transform.parent, "VRM Actions", 0, 0, 245, 30);
        footer.gameObject.SetActive(false);
        footer.anchorMin = footer.anchorMax = footer.pivot = Vector2.zero;
        footer.anchoredPosition = new Vector2(0, -10);
        equip = ActionButton("穿戴", 0, 46, Equip);
        equipLabel = equip.GetComponentInChildren<Text>(true);
        clear = ActionButton("恢复原版", 50, 61, () =>
        {
            if (target == Target.Player) session.Clear();
            else SetMonster("");
            Choose(null);
        });
        refresh = ActionButton("刷新", 115, 40, () =>
        {
            Choose(null);
            session.Refresh();
        });
        var depth = ActionButton("深度修复", 159, 80, () =>
        {
            Plugin.DepthFix.Value = !Plugin.DepthFix.Value;
        });
        depthLabel = depth.GetComponentInChildren<Text>(true);
    }

    private void MarkTab(bool active)
    {
        tab.image.color = active ? menu.lobbyTabActiveColor : menu.lobbyTabInactiveColor;
        tabLabel.color = active ? menu.lobbyTabActiveIconColor : menu.lobbyTabInactiveIconColor;
        if (active)
        {
            menu.lobbyOutfitTab.image.color = menu.lobbyTabInactiveColor;
            menu.lobbyOutfitTab.transform.GetChild(0).GetComponent<Image>().color = menu.lobbyTabInactiveIconColor;
        }
    }

    private void Card(Entry item)
    {
        var originalCard = menu.outfitSelectionPrefab;
        var cell = Element(grid, item.Info.Name, 0, 0, 70, 70);
        var button = Control(cell, originalCard.GetComponent<Button>(), () => Choose(item));
        button.image.sprite = null;
        button.image.color = new Color(.13f, .11f, .10f, .95f);
        if (item.Info.Portrait != null)
        {
            try
            {
                var texture = ModelAssets.MakeTexture(item.Info.Portrait);
                textures.Add(texture);
                float scale = 66f / Math.Max(texture.width, texture.height);
                float width = texture.width * scale, height = texture.height * scale;
                var image = Element(cell, "Portrait", (70-width)/2, (70-height)/2, width, height)
                    .gameObject.AddComponent<RawImage>();
                image.texture = texture;
                image.raycastTarget = false;
                button.targetGraphic = image;
            }
            catch (Exception e) { Plugin.Logger.LogWarning(e.Message); }
        }
        GameObject Decoration(string name)
        {
            var decoration = Object.Instantiate(originalCard.transform.Find(name).gameObject, cell, false);
            decoration.GetComponent<Image>().raycastTarget = false;
            return decoration;
        }
        Decoration("Vignette");
        var strip = Element(cell, "Caption", 2, 52, 66, 16).gameObject.AddComponent<Image>();
        strip.color = new Color(0, 0, 0, .78f);
        strip.raycastTarget = false;
        Label(cell, item.Info.Name, 4, 52, 53, 16, 10, TextAnchor.MiddleCenter);
        Decoration("Outline");
        cards.Add((item, Decoration("Selection"), Decoration("Owned")));
    }

    private void RemoveCards()
    {
        cards.Clear();
        if (grid)
            for (int i = 0; i < grid.childCount; ++i)
            {
                var cell = grid.GetChild(i).gameObject;
                cell.SetActive(false);
                Object.Destroy(cell);
            }
        foreach (var texture in textures) if (texture) Object.Destroy(texture);
        textures.Clear();
    }
}
