// SPDX-License-Identifier: AGPL-3.0-only
using Devour.ModSettingsMenu;
using Devour.VRMAvatarMod.Rendering;

namespace Devour.VRMAvatarMod.UI;

internal sealed class VrmSettings : IDisposable
{
    private readonly Session session;
    private IDisposable registration;
    private bool guest;

    internal VrmSettings(Session session)
    {
        this.session = session;
        Update();
    }

    internal void Update()
    {
        // Only a guest has a per-round host policy. Catalog changes are
        // reflected by the open wardrobe and never rebuild the menu.
        if (registration != null && guest == session.Monsters.Guest) return;
        registration?.Dispose();
        guest = session.Monsters.Guest;
        var text = Strings.Catalog;
        registration = SettingsMenu.Register(ModInfo.Id, text["mod.name"], mod =>
        {
            mod.AddCustomPage(text["page.models"], () => new Wardrobe(session), () =>
            {
                session.Clear();
                foreach (var slot in Enum.GetValues<Target>())
                    if (slot != Target.Player) session.SetMonster(slot, "");
            });
            var display = mod.AddPage(text["page.display"]);
            if (guest)
                display.AddToggle(text["option.monsters"], false, () => session.Monsters.Personal, value =>
                {
                    if (session.Monsters.Guest && value != session.Monsters.Personal) session.Monsters.Toggle();
                }, text["policy.personal"], text["policy.host"]);
            static bool CanEditCamera() => LocalView.ThirdPersonAvailable;
            display.AddToggle(text["option.third"], false, () => CanEditCamera() && Plugin.UseThirdPerson.Value,
                value => Plugin.UseThirdPerson.Value = value);
            display.ConfigureLast(null, CanEditCamera, text["camera.locked"]);
            display.AddSlider(text["option.distance"], ThirdPerson.MinDistance, ThirdPerson.MaxDistance,
                ThirdPerson.Step, ThirdPerson.DefaultDistance, () => Plugin.CameraDistance.Value,
                value => Plugin.CameraDistance.Value = value);
            display.ConfigureLast(null, CanEditCamera, text["camera.locked"]);
            display.AddToggle(text["option.depth"], true, () => Plugin.DepthFix.Value,
                value => Plugin.DepthFix.Value = value);
            display.AddSlider(text["option.light"], 0, .4f, .01f, .08f,
                () => Plugin.NightFill.Value, value => Plugin.NightFill.Value = value);
        });
    }

    public void Dispose()
    {
        registration?.Dispose();
        registration = null;
    }
}
