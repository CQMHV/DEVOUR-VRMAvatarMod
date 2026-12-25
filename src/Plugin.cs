// SPDX-License-Identifier: AGPL-3.0-only
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Devour.LocalizationAPI;
using Devour.ModSettingsMenu;
using HarmonyLib;
using Opsive.UltimateCharacterController.Character;
using Devour.VRMAvatarMod.Rendering;
using UnityEngine;

namespace Devour.VRMAvatarMod;

[BepInPlugin(ModInfo.Id, ModInfo.Title, ModInfo.Version)]
[BepInDependency(LocalizationApi.PluginId, BepInDependency.DependencyFlags.HardDependency)]
[BepInDependency(SettingsMenu.PluginId, BepInDependency.DependencyFlags.HardDependency)]
[BepInProcess("DEVOUR.exe")]
public sealed class Plugin : BasePlugin
{
    internal static ManualLogSource Logger { get; private set; }
    internal static ConfigEntry<string> Selection { get; private set; }
    internal static ConfigEntry<string> Boss { get; private set; }
    internal static ConfigEntry<string> Demon { get; private set; }
    internal static ConfigEntry<string> Offering { get; private set; }
    internal static readonly Dictionary<Target, ConfigEntry<string>> Overrides = new();
    internal static MonsterOutfits Monsters => new(Boss.Value, Demon.Value,
        Overrides.Where(p => p.Value.Value.Length != 0).ToDictionary(p => p.Key, p => p.Value.Value), Offering.Value);
    internal static ConfigEntry<bool> DepthFix { get; private set; }
    internal static ConfigEntry<bool> UseThirdPerson { get; private set; }
    internal static ConfigEntry<float> CameraDistance { get; private set; }
    internal static ConfigEntry<float> NightFill { get; private set; }
    internal static string Folder => ModInfo.ModelDirectory(Paths.GameRootPath);
    private readonly Harmony facing = new(ModInfo.Id + ".facing");
    private Driver driver;
    private IDisposable descriptions;

    internal static IDisposable BindSettings(ConfigFile config)
    {
        var text = Strings.Catalog;
        Selection = config.Bind("Wardrobe", "ModelId", "", string.Empty);
        Boss = config.Bind("Monsters", "Boss", "", string.Empty);
        Demon = config.Bind("Monsters", "Demon", "", string.Empty);
        Offering = config.Bind("Monsters", "Offering", "", string.Empty);
        DepthFix = config.Bind("Rendering", "DepthFix", true, string.Empty);
        UseThirdPerson = config.Bind("Camera", "ThirdPerson", false, string.Empty);
        CameraDistance = config.Bind("Camera", "Distance", ThirdPerson.DefaultDistance, new ConfigDescription(
            string.Empty, new AcceptableValueRange<float>(ThirdPerson.MinDistance, ThirdPerson.MaxDistance)));
        NightFill = config.Bind("Rendering", "NightFill", .08f, new ConfigDescription(
            string.Empty, new AcceptableValueRange<float>(0, .4f)));
        Overrides.Clear();
        var entries = new List<(ConfigEntryBase, LocalizedText)>
        {
            (Offering, text["role.offering"]), (Selection, text["config.model"]), (Boss, text["config.boss"]), (Demon, text["config.minion"]),
            (UseThirdPerson, text["config.third"]), (CameraDistance, text["option.distance"]),
            (DepthFix, text["config.depth"]), (NightFill, text["config.light"])
        };
        foreach (var slot in MonsterOutfits.Individuals)
        {
            var entry = config.Bind("MonsterOverrides", slot.ToString(), "", string.Empty);
            Overrides.Add(slot, entry);
            entries.Add((entry, text.Bind("config.override", text["monster." + slot])));
        }
        return ConfigDescriptions.Bind(entries.ToArray());
    }

    public override void Load()
    {
        Logger = Log;
        descriptions = BindSettings(Config);
        try
        {
            facing.Patch(AccessTools.DeclaredMethod(typeof(CharacterLocomotion), "Move",
                [typeof(float), typeof(float), typeof(float)]),
                prefix: new HarmonyMethod(typeof(FacingLock), nameof(FacingLock.BeforeMove)),
                finalizer: new HarmonyMethod(typeof(FacingLock), nameof(FacingLock.AfterMove)));
            facing.Patch(AccessTools.DeclaredMethod(typeof(UltimateCharacterLocomotion), "ApplyRotation", Type.EmptyTypes),
                prefix: new HarmonyMethod(typeof(FacingLock), nameof(FacingLock.AllowRotation)));
            Multiplayer.BoltChannel.Install();
            Rendering.SceneBodies.Install();
            driver = AddComponent<Driver>();
        }
        catch
        {
            facing.UnpatchSelf();
            descriptions.Dispose();
            throw;
        }
    }

    public override bool Unload()
    {
        FacingLock.Clear();
        facing.UnpatchSelf();
        descriptions?.Dispose();
        Rendering.SceneBodies.Uninstall();
        Multiplayer.BoltChannel.Uninstall();
        if (driver) UnityEngine.Object.Destroy(driver);
        return true;
    }
}

public sealed class Driver(IntPtr ptr) : MonoBehaviour(ptr)
{
    private Session session;
    private bool stopped;

    private void Update()
    {
        if (stopped) return;
        try
        {
            UI.EndingLocation.Poll();
            session ??= new Session();
            session.Update();
        }
        catch (Exception error) { Stop(error); }
    }

    private void LateUpdate()
    {
        try { session?.Animate(); }
        catch (Exception error) { Stop(error); }
    }

    [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
    private void Stop(Exception error)
    {
        Plugin.Logger.LogError(error);
        stopped = true;
        OnDestroy();
    }

    private void OnDestroy()
    {
        session?.Dispose();
        session = null;
    }
}
