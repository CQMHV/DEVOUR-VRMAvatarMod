// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Multiplayer;
using Devour.VRMAvatarMod.Rendering;
using Devour.VRMAvatarMod.UI;
using UnityEngine;
using Object = UnityEngine.Object;
using CameraController = Opsive.UltimateCharacterController.Camera.CameraController;

namespace Devour.VRMAvatarMod;

internal sealed class Session : IDisposable
{
    private readonly Appearance appearance;
    private readonly RemotePlayers remotes = new();
    private Task<Catalog> scan;
    private Task<Model> load;
    private ModelAssets assets;
    public ModelAssets Current => assets;
    private AvatarView view;
    private CharacterLoader player;
    private Camera camera;
    private ThirdPerson thirdPerson;
    private bool lobby;
    private float nextCheck;
    private string lastError;
    public Catalog Catalog { get; private set; } = new();
    public string Active { get; private set; } = "";
    public string Status { get; private set; } = "";
    public bool IsError { get; private set; }
    public bool Busy => scan != null || load != null;

    public Session()
    {
        appearance = new Appearance(this);
        Refresh();
    }

    private void Message(string text, bool error = false)
    {
        Status = text;
        IsError = error;

        if (error) Plugin.Logger.LogWarning(text);
        else Plugin.Logger.LogInfo(text);
    }

    public void Refresh()
    {
        if (Busy) return;
        lastError = null;
        string path = Plugin.Folder;
        scan = Task.Run(() => Catalog.Scan(path));
        Message("正在扫描本地模型…");
    }

    private void Select(Entry entry)
    {
        if (Busy) return;
        load = Task.Run(entry.Load);
        Message("正在载入 " + entry.Info.Name + "…");
    }

    public void Clear()
    {
        load = null;
        Release();
        Plugin.Selection.Value = "";
        Message("已恢复游戏角色。");
    }

    private void Release()
    {
        thirdPerson?.Dispose();
        thirdPerson = null;
        view?.Dispose();
        view = null;
        assets?.Dispose();
        assets = null;
        Active = "";
        lastError = null;
    }

    private void CompleteJobs()
    {
        if (scan is { IsCompleted: true } finished)
        {
            scan = null;
            Catalog = finished.GetAwaiter().GetResult();
            foreach (var error in Catalog.Issues) Plugin.Logger.LogWarning(error);
            Message($"找到 {Catalog.Models.Count} 个模型，{Catalog.Issues.Count} 个异常文件。");
            string id = Plugin.Selection.Value;
            if (id.Length == 0) return;
            if (Catalog.Find(id) is { } entry) Select(entry);
            else
            {
                Release();
                Message("未找到已选模型，当前使用游戏角色。检查文件后请点击刷新。", true);
            }
        }
        if (load is { IsCompleted: true } loaded)
        {
            load = null;
            var data = loaded.GetAwaiter().GetResult();
            Wear(data.Info, new ModelAssets(data));
        }
    }

    public void Wear(Details info, ModelAssets replacement)
    {
        AvatarView candidate = null;
        try
        {
            if (!replacement.IsUsable) throw new InvalidDataException("Invalid mesh resources.");
            if (Ready()) candidate = new AvatarView(player, replacement);
        }
        catch
        {
            candidate?.Dispose();
            replacement.Dispose();
            throw;
        }
        view?.Dispose();
        assets?.Dispose();
        view = candidate;
        assets = replacement;
        Active = info.Id;
        lastError = null;
        Plugin.Selection.Value = Active;
        Message($"已穿戴 {info.Name}。在选角界面预览，进入对局后按 F5 查看。");
    }

    public void Update()
    {
        try { CompleteJobs(); }
        catch (Exception error)
        {
            Plugin.Logger.LogError(error);
            Message("模型读取失败 · " + error.Message, true);
        }
        try { appearance.Update(); }
        catch (Exception error)
        {
            appearance.Dispose();
            Plugin.Logger.LogError(error);
        }
        remotes.Tick(SteamRoom.Current, Catalog, Active, player);
        if (assets == null) return;
        if (Time.unscaledTime >= nextCheck)
        {
            nextCheck = Time.unscaledTime + .5f;
            FindPlayer();
        }
        if (!lobby && camera && view != null && Input.GetKeyDown(KeyCode.F5))
        {
            if (thirdPerson == null)
            {
                thirdPerson = new ThirdPerson();
                Message("已开启第三人称，再按 F5 切回第一人称。");
            }
            else
            {
                thirdPerson.Dispose();
                thirdPerson = null;
                view.Hide();
                Message("已切回第一人称。");
            }
        }
    }

    private bool Ready() => player && player.hasLoadedOutfit && player.behaviour && player.behaviour.animator &&
        player.hipsTransform && player.skinnedMeshRenderers is { Length: > 0 };

    private void FindPlayer()
    {
        var menu = Object.FindObjectOfType<SurvivalLobbyController>();
        lobby = menu && menu.m_SurvivalPlayer;
        camera = lobby ? null : Camera.main;
        var controller = camera && !camera.stereoEnabled ? camera.GetComponent<CameraController>() : null;
        var local = lobby ? menu.m_SurvivalPlayer : controller && controller.isActiveAndEnabled ? controller.Character : null;
        var current = local ? local.GetComponent<CharacterLoader>() : null;
        if (player != current)
        {
            player = current;
            lastError = null;
            if (player) Plugin.Logger.LogInfo($"Local character acquired. Lobby={lobby}, object={player.name}.");
        }
        if (!player || lobby)
        {
            thirdPerson?.Dispose();
            thirdPerson = null;
        }
        if (!assets.IsUsable)
        {
            var entry = Catalog.Find(Active);
            Release();
            if (entry != null && !Busy) Select(entry);
            return;
        }
        if (view != null && view.Matches(player)) return;
        view?.Dispose();
        view = null;
        if (!Ready() || lastError != null) return;
        try
        {
            view = new AvatarView(player, assets);
            lastError = null;
        }
        catch (Exception error) { BindingError(error); }
    }

    private void BindingError(Exception error)
    {
        view?.Dispose();
        view = null;
        if (lastError == error.Message) return;
        lastError = error.Message;
        Plugin.Logger.LogError(error);
        Message("角色绑定失败 · " + error.Message, true);
    }

    public void Animate()
    {
        remotes.Animate();
        appearance.Animate();
        try
        {
            bool inGame = !lobby && thirdPerson != null && camera && camera.isActiveAndEnabled && player;
            thirdPerson?.Prepare(inGame ? camera : null, player ? player.transform : null, view);
            assets?.SetNightFill(inGame);
            view?.Animate(lobby || inGame);
        }
        catch (Exception error) { BindingError(error); }
    }

    public void Dispose()
    {
        remotes.Dispose();
        appearance.Dispose();
        Release();
    }
}
