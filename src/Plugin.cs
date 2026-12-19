// SPDX-License-Identifier: AGPL-3.0-only
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace Devour.VRMAvatarMod;

[BepInPlugin(ModInfo.Id, ModInfo.Title, ModInfo.Version)]
[BepInProcess("DEVOUR.exe")]
public sealed class Plugin : BasePlugin
{
    internal static ManualLogSource Logger { get; private set; }
    internal static ConfigEntry<string> Selection { get; private set; }
    internal static ConfigEntry<float> NightFill { get; private set; }
    internal static string Folder => ModInfo.ModelDirectory(Paths.GameRootPath);
    private Driver driver;

    public override void Load()
    {
        Logger = Log;
        Selection = Config.Bind("Wardrobe", "ModelId", "", "Local VRM model ID. Empty selects the original character.");
        NightFill = Config.Bind("Rendering", "NightFill", .08f, new ConfigDescription(
            "Minimum avatar color in third person. Set to 0 for scene lighting only.",
            new AcceptableValueRange<float>(0, .4f)));
        driver = AddComponent<Driver>();
        Log.LogInfo($"{ModInfo.Title} {ModInfo.Version} | Appearance / VRM | F5 third person | {Folder}");
    }

    public override bool Unload()
    {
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
