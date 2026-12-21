// SPDX-License-Identifier: AGPL-3.0-only
using Devour.LocalizationAPI;
using UnityEngine;
using UnityEngine.UI;

namespace Devour.VRMAvatarMod;

internal static class Strings
{
    internal static readonly ModLocalizer Catalog = ModLocalizer.LoadFor(
        typeof(Strings).Assembly, "Devour.VRMAvatarMod.Localization.json");

    internal static string Get(string key, params object[] args) => Catalog.Get(key, args);
    internal static Font Font(Text template) =>
        LocalizationApi.LanguageFont ? LocalizationApi.LanguageFont : template.font;

    internal static void RefreshFont(Text template, params Transform[] roots)
    {
        var font = Font(template);
        foreach (var root in roots)
            foreach (var label in root.GetComponentsInChildren<Text>(true))
                label.font = font;
    }
}
