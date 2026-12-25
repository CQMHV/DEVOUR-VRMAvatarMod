// SPDX-License-Identifier: AGPL-3.0-only
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace Devour.VRMAvatarMod.UI;

// Work exclusively on the cloned set. Never dispatch the director's global
// signals (which also control the HUD, match manager, audio and results).
internal sealed class EndingEffects
{
    private readonly List<Action<float, float>> actions = new();
    private float previous = -1;

    internal void Evaluate(float time)
    {
        foreach (var apply in actions) apply(previous, time);
        previous = time;
    }

    private void At(float cue, Action<bool> change)
    {
        actions.Add((last, now) =>
        {
            if (last < 0 || (last >= cue) != (now >= cue)) change(now >= cue);
        });
    }

    private void Emit(ParticleSystem system, float cue)
    {
        if (!system) return;
        actions.Add((last, now) =>
        {
            if (now < cue)
            {
                if (last >= cue || last < 0) system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                return;
            }
            bool restart = last < cue || now < last;
            if (restart || now > last) system.Simulate(now - (restart ? cue : last), true, restart, false);
        });
    }

    private void Lockers(AsylumMorgueEndingController morgue, int players)
    {
        // The original close coroutine needs a running match. Use the local
        // door clips as Molly passes each handle, including backwards seeks.
        for (int i = 0; i < morgue.m_morgueLockerDoors.Length; i++)
        {
            var door = morgue.m_morgueLockerDoors[i];
            bool occupied = i >= morgue.m_morgueLockerDoors.Length - players;
            var handle = morgue.m_morgueLockerDoorHandles[i];
            float at = float.PositiveInfinity;
            door.speed = 0;
            actions.Add((last, t) =>
            {
                if (t < last) at = float.PositiveInfinity;
                var local = morgue.azazel.transform.parent;
                float passed = local.InverseTransformPoint(handle.position).z -
                    local.InverseTransformPoint(morgue.azazel.transform.position).z;
                if (passed >= 0 && t >= 2) at = Math.Min(at, t - passed / 2);
                door.Play(!occupied ? "Base Layer.Closed" : t < at ? "Base Layer.Open" :
                    "Base Layer.Close", 0, Mathf.Clamp01(t - at));
                door.Update(0);
            });
        }
    }

    private void BloodTracks(PlayableDirector director)
    {
        var timeline = director.playableAsset.Cast<TimelineAsset>();
        for (int i = 0; i < timeline.outputTrackCount; i++)
        {
            var track = timeline.GetOutputTrack(i);
            if (!track.TryCast<ActivationTrack>() || track.name != "BloodTrack") continue;
            var root = director.GetGenericBinding(track).Cast<GameObject>();
            float start = (float)track.start;
            foreach (var driver in root.GetComponentsInChildren<BFX_ManualAnimationUpdate>(true))
            {
                // Keep native OnEnable so the renderer and property block are
                // initialized by the same activation clip as in the game.
                actions.Add((_, time) =>
                {
                    if (!driver.gameObject.activeInHierarchy) return;
                    driver.currentTime = Mathf.Max(0, time - start - Time.deltaTime) * driver.BloodSettings.AnimationSpeed;
                    driver.Update();
                });
            }
        }
    }

    private void Burn(Renderer part, float begin, float end, Func<Material, Material> select = null,
        string parameter = "_DissolveAmount")
    {
        if (!part) return;
        var slots = part.sharedMaterials;
        for (int i = 0; i < slots.Length; i++)
        {
            if (!slots[i]) continue;
            var mat = select == null ? slots[i] : select(slots[i]);
            if (!mat || !mat.HasProperty(parameter)) continue;
            slots[i] = mat;
            int index = i;
            var block = new MaterialPropertyBlock();
            actions.Add((_, t) =>
            {
                part.GetPropertyBlock(block, index);
                block.SetFloat(parameter, Mathf.InverseLerp(begin, end, t));
                part.SetPropertyBlock(block, index);
            });
        }
        part.sharedMaterials = slots;
    }

    internal EndingEffects(GameObject scene, Ending ending, int players, PlayableDirector director, EndingSignals cues)
    {
        var nodes = scene.GetComponentsInChildren<Transform>(true);
        GameObject Find(string name) => nodes.First(t => t.name == name).gameObject;
        T Get<T>() where T : Component => scene.GetComponentInChildren<T>(true);

        // Activation tracks toggle each blood prefab separately. Only restore
        // the local shader drivers, never a prefab's game logic.
        foreach (var script in scene.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (script.GetIl2CppType().Name is "BFX_BloodSettings" or "BFX_ShaderProperies" or
                "BFX_DecalSettings" or "BFX_ManualAnimationUpdate" or "LightAnimationSimple" or
                "GenericIKLookAtTarget" or "SlaughterhouseDunkerEndingNathanController" or
                "TownGraveyardEndingSamController" or "TownSaloonEndingSamController" or
                "CarnivalBalloonEndingKaiController" or "AsylumWinMollyController" or "TiltRotation")
                script.enabled = true;
        }
        foreach (var crow in scene.GetComponentsInChildren<CutsceneCrowController>(true))
        {
            var animator = crow.GetComponent<Animator>();
            if (animator) animator.fireEvents = true;
        }
        switch (ending.Map, ending.Number)
        {
            case (Target.Anna, 0):
                var farm = Get<WinEndingController>();
                foreach (var part in new[] { farm.m_annaBodyRenderer, farm.m_annaEyesRenderer,
                    farm.m_annaHairRenderer, farm.m_annaHorns1Renderer, farm.m_annaHorns2Renderer, farm.m_annaTopRenderer })
                    Burn(part, cues["AnnaCatchFire"], 34);
                Emit(farm.m_annaBurnParticleSystem, cues["AnnaCatchFire"]);
                if (farm.m_WildFireParticleSystem)
                {
                    var fire = farm.m_WildFireParticleSystem.transform;
                    var scale = fire.localScale;
                    actions.Add((_, t) => fire.localScale = scale * (1 + Mathf.Clamp01(t - cues["BoostFlames"])));
                }
                break;
            case (Target.Molly, 1):
                var zap = Find("Electricity");
                actions.Add((_, t) => zap.SetActive(t >= 13 && t < ending.Players[0].Clips[0].End));
                break;
            case (Target.Molly, 3):
                Lockers(Get<AsylumMorgueEndingController>(), players);
                break;
            case (Target.Molly, 0):
                var molly = Get<AsylumWinMollyController>();
                var asylum = Get<AsylumWinEndingController>();
                foreach (var part in asylum.bodyRenderers)
                    Burn(part, 11, 11 + asylum.m_burningDuration, _ => asylum.winBodyMat);
                Emit(asylum.smokeParticleSystem, 11);
                At(cues["LookAtCamera"], on => { if (on) molly.LookAtCamera(); else molly.lookAt = false; });
                At(cues["StopLookAtCamera"], on => { if (on) molly.StopLookAtCamera(); else molly.stopLookAt = false; });
                break;
            case (Target.Nathan, 3):
                BloodTracks(director);
                break;
            case (Target.Zara, 0):
                Emit(Get<InnWinEndingController>().zaraFootDust, cues["ForceZaraDustOnFeet"]);
                break;
            case (Target.Sam, 1):
                var town = Get<TownGhostEndingController>();
                foreach (var spray in town.playerBloodSplashes.Take(players))
                    At(cues["PlayPlayerBloodSplashes"], spray.SetActive);
                At(cues["SamLookAtCamera"], on => town.samLookAtTarget.enabled = on);
                break;
            case (Target.Sam, 0):
                var church = Get<TownWinEndingController>();
                Burn(church.samBody, cues["BurnSam"], cues["BurnChurch"], m => m.name.Contains("Face") ? church.samFaceBurningMat :
                    m.name.Contains("Body") ? church.samBodyBurningMat : null, "_StartBurning");
                Burn(church.samBeard, cues["BurnSam"], cues["BurnChurch"], _ => church.samBeardBurningMat, "_StartBurning");
                At(cues["BurnChurch"], Find("Interior Church Burn").SetActive);
                At(cues["BurnChurch"], Find("Exterior Church Burn").SetActive);
                break;
            case (Target.Nathan, 0):
                var slaughter = Get<SlaughterhouseWinEndingController>();
                At(cues["PlayHookSwing"], on => { if (on) slaughter.PlayHookSwing(); else slaughter.hookDynamicBone.enabled = false; });
                At(cues["HideNathanRenderers"], hide =>
                {
                    foreach (var part in slaughter.nathanSkinnedMeshRenderers)
                        if (part) part.forceRenderingOff = hide;
                });
                At(cues["FadeOutParticles"], stop =>
                {
                    foreach (var part in slaughter.m_DunkerParticleSystems)
                        if (stop) part.Stop(false); else if (previous >= 30) part.Play(false);
                });
                break;
            case (Target.April, 0):
                var manor = Get<ManorWinEndingController>();
                var veil = manor.VeilClothAccel;
                float initial = veil.ForceUp;
                float strike = cues["Decapitate"];
                foreach (var cloth in manor.AzazelAprilAnimator.GetComponentsInChildren<ClothExternalAcceleration>(true))
                    cloth.enabled = true;
                actions.Add((_, t) => veil.ForceUp = Ending.VeilLift(initial, t - strike));
                // BloodPool has its own activation track in the director.
                break;
            case (Target.Kai, 1):
                var balloon = Get<CarnivalBalloonEndingController>();
                for (int i = 0; i < balloon.PlayerPositions.Length; i++)
                {
                    var mount = balloon.PlayerPositions[i];
                    // A vacant seat also owns five balloon meshes and a rope anchor.
                    mount.gameObject.SetActive(ending.Includes(i, players));
                    foreach (var part in mount.GetComponentsInChildren<Transform>(true))
                        if (part.name.StartsWith("Rope ", StringComparison.Ordinal) && part.name != "Rope Anchor")
                            part.gameObject.SetActive(i < players);
                }
                var kai = balloon.KaiController;
                At(cues["LookAtPlayers"], look => kai.startLooking = look);
                break;
            case (Target.Kai, 0):
                var ritual = Get<CarnivalWinEndingController>();
                Burn(ritual.KaiHairRenderer, cues["DoRitual"], cues["StopPentagram"], _ => ritual.HairDissolve);
                Burn(ritual.KaiBodyRenderer, cues["DoRitual"], cues["StopPentagram"], m =>
                    m.name.Contains("Face") ? ritual.FaceDissolve :
                    m.name.Contains("Pants") ? ritual.PantsDissolve :
                    m.name.Contains("Clothes") ? ritual.ClothesDissolve : null);
                foreach (var ball in ritual.CrystalBalls)
                    if (ball) At(cues["DoRitual"], ball.SetActive);
                At(cues["StopPentagram"], stop =>
                {
                    if (stop) ritual.StopPentagram();
                    else if (previous >= 0)
                        foreach (var flame in ritual.PentagramParticles) if (flame) flame.Play();
                });
                break;
        }
    }
}
