// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Multiplayer;
using Devour.VRMAvatarMod.Rendering;
using Devour.VRMAvatarMod.UI;
using Devour.LocalizationAPI;
using UnityEngine;
using Object = UnityEngine.Object;
using CameraController = Opsive.UltimateCharacterController.Camera.CameraController;

namespace Devour.VRMAvatarMod;

internal sealed class Session : IDisposable
{
    private readonly Appearance appearance;
    private readonly VrmSettings settings;
    internal MonsterViews Monsters { get; } = new();

    private readonly RemotePlayers remotes = new();
    private Task<Catalog> scan;
    private Task<Model> load;
    private ModelAssets assets;
    public ModelAssets Current => assets;
    private AvatarView view;
    private CharacterLoader player, matchPlayer;
    private ThirdPerson thirdPerson;
    private bool lobby, pointerWarning;
    internal bool WardrobeOpen { get; set; }
    private readonly List<AvatarView> lobbyViews = new();
    private bool wasEmoting;
    private bool IsEmoting => !lobby && player && player.isActiveAndEnabled &&
        player.behaviour && player.behaviour.emoteStateActive;
    private float nextCheck;
    private string lastError;
    public Catalog Catalog { get; private set; } = new();
    public string Active { get; private set; } = "";
    private LocalizedText message;
    public string Status => message.Value;
    public bool Busy => scan != null || load != null;

    public string SelectedId(Target target) => target switch
    {
        Target.Boss => Plugin.Boss.Value,
        Target.Demon => Plugin.Demon.Value,
        Target.Offering => Plugin.Offering.Value,
        Target.Player => Active,
        _ => Plugin.Overrides[target].Value
    };

    internal void SetMonster(Target target, string id)
    {
        var entry = target switch
        {
            Target.Boss => Plugin.Boss,
            Target.Demon => Plugin.Demon,
            Target.Offering => Plugin.Offering,
            _ => Plugin.Overrides[target]
        };
        entry.Value = id;
    }

    public Session()
    {
        appearance = new Appearance(this);
        Refresh();
        settings = new VrmSettings(this);
    }

    private void Message(LocalizedText text, bool error = false)
    {
        message = text;
        if (error) Plugin.Logger.LogWarning(LocalizationApi.CurrentLanguage == null ? text.Key : text.Value);
    }

    private bool browseOnly;
    public void Refresh(bool browse = false)
    {
        if (Busy) return;
        lastError = null;
        browseOnly = browse;
        string path = Plugin.Folder;
        scan = Task.Run(() => Catalog.Scan(path));
        Message(Strings.Catalog["status.scanning"]);
    }

    private void Select(Entry entry)
    {
        if (Busy) return;
        load = Task.Run(entry.Load);
        Message(Strings.Catalog.Bind("status.load", entry.Info.Name));
    }

    public void Clear()
    {
        load = null;
        Release();
        Plugin.Selection.Value = "";
        if (matchPlayer) SceneBodies.Remember(matchPlayer, null);
        Message(Strings.Catalog["status.restored"]);
    }

    private void Release(bool clearSelection = true)
    {
        FacingLock.Clear();
        thirdPerson?.Dispose();
        thirdPerson = null;
        view?.Dispose();
        view = null;
        assets?.Dispose();
        assets = null;
        if (clearSelection) Active = "";
        lastError = null;
    }

    private void CompleteJobs()
    {
        if (scan is { IsCompleted: true } finished)
        {
            scan = null;
            Catalog = finished.GetAwaiter().GetResult();
            foreach (var error in Catalog.Issues) Plugin.Logger.LogWarning(error);
            Message(Strings.Catalog.Bind("model.count", Catalog.Models.Count, Catalog.Issues.Count));
            if (browseOnly) return;
            string id = Plugin.Selection.Value;
            if (id.Length == 0) return;
            if (Catalog.Find(id) is { } entry) Select(entry);
            else
            {
                Release();
                Message(Strings.Catalog["status.missing"], true);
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
        if (matchPlayer) SceneBodies.Remember(matchPlayer, Catalog.Find(Active));
        Message(Strings.Catalog.Bind("status.equipped", info.Name));
    }

    public void Update()
    {
        try { CompleteJobs(); }
        catch (Exception error)
        {
            Plugin.Logger.LogError(error);
            Message(Strings.Catalog["status.readError"], true);
        }
        try { appearance.Update(); }
        catch (Exception error)
        {
            appearance.Dispose();
            Plugin.Logger.LogError(error);
        }
        // A player wearing the stock outfit still needs a local identity for co-op.
        if (Time.unscaledTime >= nextCheck &&
            (assets != null || load != null || (Photon.Bolt.BoltNetwork.IsRunning && !Photon.Bolt.BoltNetwork.IsSinglePlayer)))
        {
            nextCheck = Time.unscaledTime + .5f;
            FindPlayer();
        }
        remotes.Tick(Catalog, Active, lobby || !matchPlayer ? player : matchPlayer, Monsters.Advertised);
        Monsters.Update(Catalog, remotes.Monsters);
        UpdateCameraKeys();
        settings.Update();
    }

    private static bool Usable(Camera shot) => shot && shot.isActiveAndEnabled && !shot.stereoEnabled &&
        !shot.orthographic && !shot.targetTexture && shot.cameraType == CameraType.Game &&
        (shot.cullingMask & ~(1 << 5)) != 0;

    private readonly record struct Shot(Camera Camera, ViewContext Context, bool Orbit, Transform Pivot, bool Body)
    {
        internal bool Ready => !Context.Cinematic && (Camera || Context.Orbit || Body);
    }

    // LateUpdate supplies input once. The render callback validates the actual
    // camera again after the director has had a chance to switch it.
    private Shot CurrentShot()
    {
        if (lobby || !player || !player.behaviour) return default;
        var local = player.behaviour;
        var game = local.m_Survival;
        var doll = SceneBodies.CarriedBody(player);
        var shot = Camera.main;
        if (doll && doll.ragdollCamera && doll.ragdollCamera.activeInHierarchy)
        {
            var carried = doll.ragdollCamera.GetComponentInChildren<Camera>();
            if (Usable(carried)) shot = carried;
        }
        var drop = ViewContext.DropCamera(game);
        if (drop && drop.activeInHierarchy)
        {
            var execution = drop.GetComponent<Camera>();
            if (Usable(execution)) shot = execution;
        }
        if (!Usable(shot)) shot = game && Usable(game.m_mainCamera) ? game.m_mainCamera : null;
        if (shot && shot.GetComponentInParent<GameUI>()) return default;
        var context = ViewContext.Resolve(shot, game, local);
        if (context.Cinematic) return new(null, context, false, null, false);
        bool detached = !local.cameraController || !local.cameraController.isActiveAndEnabled;
        bool orbit = context.Orbit || doll || IsEmoting || detached;
        // An execution set can be far from the physical player. Use its camera
        // pivot, never the hips of the hidden network player.
        Transform pivot = doll && shot && shot.gameObject == doll.ragdollCamera ? doll.spine :
            context.Staged || context.Kind == ShotKind.Attack ? null : player.hipsTransform;
        return new(shot, context, orbit, pivot, doll);
    }

    private ViewContext? RenderContext(Camera actual, bool switched)
    {
        if (!Usable(actual) || lobby || !player || !player.behaviour) return null;
        var local = player.behaviour;
        var context = ViewContext.Resolve(actual, local.m_Survival, local);
        return !switched || context.Staged ? context : null;
    }

    private void UpdateCameraKeys()
    {
        if (!LocalView.ThirdPersonAvailable)
        {
            FacingLock.Clear();
            return;
        }
        bool switchView = Input.GetKeyDown(KeyCode.F5);
        bool tab = Input.GetKeyDown(KeyCode.Tab);
        float wheel = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)
            ? Input.mouseScrollDelta.y : 0;
        if (!switchView && !tab && wheel == 0 && !FacingLock.Active) return;
        var local = player ? player.behaviour : null;
        var ui = local ? local.gameUI : null;
        var shot = CurrentShot();
        if (!Application.isFocused || !ui || !LocalView.CanSwitch(lobby, view != null, shot.Ready,
            WardrobeOpen || ui.UIOpen() || ui.EmotesIsOpen() || ui.isVoteActive))
        {
            FacingLock.Clear();
            return;
        }
        if (switchView) Plugin.UseThirdPerson.Value = !Plugin.UseThirdPerson.Value;
        if (!tab && wheel == 0 && !FacingLock.Active) return;
        if (!Plugin.UseThirdPerson.Value)
        {
            FacingLock.Clear();
            return;
        }

        if (wheel != 0)
            Plugin.CameraDistance.Value = ThirdPerson.Zoom(Plugin.CameraDistance.Value, wheel);
        if (shot.Orbit || !local.isActiveAndEnabled)
        {
            FacingLock.Clear();
            return;
        }
        if (!tab && !FacingLock.Active) return;
        var input = local.devourInput;
        var handler = local.locomotionHandler;
        bool moving = input && handler && (input.GetAxisRaw(handler.HorizontalInputName) != 0 ||
            input.GetAxisRaw(handler.ForwardInputName) != 0);
        FacingLock.Update(local.locomotion, tab, moving);
    }

    private bool Ready() => player && player.hasLoadedOutfit && player.behaviour && player.behaviour.animator &&
        player.hipsTransform && player.skinnedMeshRenderers is { Length: > 0 };

    private void FindPlayer()
    {
        var menu = Object.FindObjectOfType<SurvivalLobbyController>();
        bool wasLobby = lobby;
        lobby = menu && menu.m_SurvivalPlayer;
        if (wasLobby != lobby)
        {
            matchPlayer = null;
            SceneBodies.Clear();
        }
        // An emote camera may have no gameplay controller. Keep the previously
        // identified character until the emote releases it.
        var current = player;
        if (!IsEmoting)
        {
            var camera = lobby ? null : Camera.main;
            var controller = camera && !camera.stereoEnabled ? camera.GetComponent<CameraController>() : null;
            var local = lobby ? menu.m_SurvivalPlayer : controller && controller.isActiveAndEnabled ? controller.Character : null;
            current = local ? local.GetComponent<CharacterLoader>() : null;
            if (!lobby && matchPlayer && matchPlayer.entity && matchPlayer.entity.IsAttached &&
                matchPlayer.behaviour && matchPlayer.behaviour.m_Survival &&
                (!current || matchPlayer.behaviour.jumpScareActive || matchPlayer.behaviour.IsBeingCarried()))
                current = matchPlayer;
        }
        if (player != current)
        {
            FacingLock.Clear();
            player = current;
            lastError = null;
        }
        // A cinematic can detach the gameplay camera without replacing the network player.
        if (!lobby && player) matchPlayer = player;
        if (matchPlayer) SceneBodies.Remember(matchPlayer, Catalog.Find(Active));
        if (assets == null) return;
        if (!assets.IsUsable)
        {
            var entry = Catalog.Find(Active);
            // Rebuilding Unity resources does not mean the player selected the stock outfit.
            Release(clearSelection: entry == null);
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
        Message(Strings.Catalog["status.bindError"], true);
    }

    public void Animate()
    {
        Monsters.Animate();
        SceneBodies.Animate();
        lobbyViews.Clear();
        if (lobby && !WardrobeOpen)
        {
            if (view != null) lobbyViews.Add(view);
            remotes.CollectLobbyViews(lobbyViews);
        }
        var room = BoltChannel.Lobby(lobby);
        try { appearance.Interact(lobbyViews, WardrobeOpen, room); }
        catch (Exception error)
        {
            appearance.ClearPointer();
            if (!pointerWarning) Plugin.Logger.LogWarning("[Lobby springs] " + error);
            pointerWarning = true;
        }
        remotes.Animate();
        appearance.Animate();
        try
        {
            bool emote = IsEmoting;
            bool requested = LocalView.ThirdPersonAvailable && Plugin.UseThirdPerson.Value && view != null;
            var shot = requested ? CurrentShot() : default;
            var mode = LocalView.Select(lobby, player, emote, requested, shot.Ready);
            if (!mode.OffsetCamera || shot.Orbit) FacingLock.Clear();
            if (mode.OffsetCamera) thirdPerson ??= new ThirdPerson(RenderContext);
            else if (thirdPerson != null && (!requested || lobby || !player))
            {
                thirdPerson.Dispose();
                thirdPerson = null;
            }
            bool look = mode.OffsetCamera && shot.Orbit && Application.isFocused && !WardrobeOpen;
            if (look)
            {
                var ui = player.behaviour.gameUI;
                look = ui && !ui.UIOpen() && !ui.EmotesIsOpen() && !ui.isVoteActive;
            }
            thirdPerson?.Prepare(mode.OffsetCamera ? shot.Camera : null, player ? player.transform : null, view,
                shot.Orbit, shot.Pivot, look ? Input.GetAxisRaw("Mouse X") : 0, look ? Input.GetAxisRaw("Mouse Y") : 0);
            assets?.SetNightFill(!lobby && mode.Show);
            view?.Animate(mode.Show && !shot.Body);
            if (emote != wasEmoting)
            {
                wasEmoting = emote;
                if (!emote) nextCheck = 0;
            }
        }
        catch (Exception error) { BindingError(error); }
    }

    public void Dispose()
    {
        settings.Dispose();
        SceneBodies.Clear();
        Monsters.Dispose();
        remotes.Dispose();
        appearance.Dispose();
        Release();
    }
}
