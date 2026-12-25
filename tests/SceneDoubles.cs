// SPDX-License-Identifier: AGPL-3.0-only
// Host boundaries for the production scene managers. No Unity installation required.
using Devour.VRMAvatarMod.Models;
using Photon.Bolt;
using UnityEngine;
using UObject = UnityEngine.Object;

namespace UnityEngine
{
    internal partial class Object
    {
        public static readonly List<Object> World = new();
        public static T[] FindObjectsOfType<T>() => World.Where(o => o).OfType<T>().ToArray();
        public static T FindObjectOfType<T>() => FindObjectsOfType<T>().FirstOrDefault();
        private static int next;
        private readonly int id = ++next;
        public int GetInstanceID() => id;
        public bool Destroyed { get; set; }
        public static implicit operator bool(Object instance) => instance != null && !instance.Destroyed;
        public string name { get; set; }
    }
    internal class GameObject : Object
    {
        private Transform root;
        public Transform transform => root ??= new();
        public Behaviour Component { get; set; }
        public T GetComponent<T>() where T : class => Component as T;
        public T GetComponentInParent<T>() where T : class => Component as T;
        public bool activeInHierarchy = true;
        public bool activeSelf => activeInHierarchy;
        public void SetActive(bool value) => activeInHierarchy = value;
        public Animator[] Rigs = [];
        public SkinnedMeshRenderer[] Skins = [];
        public T[] GetComponentsInChildren<T>(bool inactive) =>
            typeof(T) == typeof(SkinnedMeshRenderer) ? Skins.OfType<T>().ToArray() : Rigs.OfType<T>().ToArray();
    }
    internal class Behaviour : Object
    {
        public GameObject gameObject = new();
        public bool enabled = true;
        public bool isActiveAndEnabled => enabled && gameObject.activeInHierarchy;
        public Animator Owner { get; set; }
        public T GetComponentInParent<T>(bool inactive = false) where T : class => Owner as T;
    }
    internal class Transform : Behaviour
    {
        public Quaternion rotation { get; set; }
        public Quaternion localRotation { get; set; }
        public Vector3 localPosition { get; set; }
        public Vector3 localScale { get; set; } = new(1, 1, 1);
        public Vector3 position
        {
            get => (parent?.position ?? default) + localPosition;
            set => localPosition = value - (parent?.position ?? default);
        }
        public Transform parent { get; set; }
        public float Scale = 1;
        public Dictionary<string, Transform> Children = new();
        public Transform Find(string path) => Children.GetValueOrDefault(path);
        public bool IsChildOf(Transform root) => Owner?.transform == root || parent == root;
        public T GetComponentInChildren<T>() where T : class => Owner as T;
        public T[] GetComponentsInChildren<T>(bool inactive) => Owner.GetComponentsInChildren<T>(inactive);
    }
    internal class Avatar : Object { public bool isHuman = true; }
    internal enum AnimatorCullingMode { AlwaysAnimate, CullUpdateTransforms, CullCompletely }
    internal class Animator : Behaviour
    {
        public Transform transform = new();
        public Avatar avatar = new();
        public bool isHuman => avatar.isHuman;
        public AnimatorCullingMode cullingMode;
        public bool isInitialized = true;
        public int Failures, Attempts;
        public Devour.VRMAvatarMod.Rendering.HumanoidRig? Skeleton { get; set; }
        public Renderer[] BoundParts { get; set; }
        public Devour.VRMAvatarMod.Rendering.PlayerFace Expression;
        public CharacterLoader Speaker;
        public bool Visible;
        public T[] GetComponentsInChildren<T>(bool inactive) =>
            new Renderer[] { new SkinnedMeshRenderer { Owner = this } }.OfType<T>().ToArray();
    }
    internal class Rigidbody : Behaviour
    {
        public Transform transform = new();
        public bool isKinematic { get; set; }
    }
    internal partial class Renderer : Behaviour { }
    internal class MeshRenderer : Renderer { }
    internal class SkinnedMeshRenderer : Renderer
    {
        public Transform transform = new();
        public readonly Dictionary<int, float> Weights = new();
        public void SetBlendShapeWeight(int index, float weight) => Weights[index] = weight;
        public bool sharedMesh = true;
        public Transform rootBone { get; set; }
    }
    internal static class Time { public static float unscaledDeltaTime => .016f; public static float unscaledTime; }
}

namespace UnityEngine.SceneManagement
{
    internal static class SceneManager
    {
        public static int Handle;
        public static Scene GetActiveScene() => new(Handle);
        internal record struct Scene(int handle);
    }
}

namespace Photon.Bolt
{
    internal class IEnemyBasicState { }
    internal class EntityEventListener<T> : Behaviour { public BoltEntity entity { get; set; } }
    internal class BoltEntity : UObject
    {
        public bool HasControl { get; set; }
        public bool IsAttached = true;
        public BoltEntity NetworkId => this;
        public ulong PackedValue = 1;
        public CharacterLoader Loader { get; set; }
        public T GetComponent<T>() where T : class => Loader as T;
    }
    internal class IPlayerState
    {
        public nint Pointer = 1;
        public int ConnectionId = 7;
        public string PlayerId = "player";
    }
    internal class BoltNetwork
    {
        public static bool IsRunning => true;
        public static bool IsSinglePlayer => false;
        public static bool IsServer => Server == null;
        public static BoltNetwork Server { get; set; }
        public nint Pointer => 1;
    }
}

namespace HarmonyLib
{
    internal class Harmony
    {
        public Harmony(string name) { }
        public static readonly Dictionary<(Type, string), HarmonyMethod> Patches = new();
        public void Patch((Type, string) original, HarmonyMethod postfix) => Patches.Add(original, postfix);
        public void UnpatchSelf() => Patches.Clear();
    }
    internal record HarmonyMethod(Type Type, string Name);
    internal static class AccessTools { public static (Type, string)? Method(Type type, string name) => (type, name); }
}

internal class CharacterLoader : Behaviour
{
    public IPlayerState state = new();
    public BoltEntity entity = new();
    public CharacterLoader behaviour => this;
    public bool hasLoadedOutfit = true, hipsTransform = true;
    public Animator animator = new();
    public SkinnedMeshRenderer[] skinnedMeshRenderers = [new()];
    public CharacterLoader() => entity.Loader = this;
}
internal class CutsceneCharacterLoader : Behaviour { public Transform transform = new() { Owner = new() }; }
internal class KnockoutRagdoll : Behaviour
{
    public GameObject ragdollCamera;
    public Animator animator = new();
    public SkinnedMeshRenderer[] renderers = [new()];
}
internal class SurvivalAzazelBehaviour : Behaviour
{
    public T GetComponent<T>() where T : class => this as T;
    public Animator animator = new();
    public BoltEntity entity = new();
    public KnockoutRagdoll knockoutRagdoll = new();
    public SkinnedMeshRenderer[] bodyRenderers = [new()], eyesRenderers = [];
}
internal class AzazelSamBehaviour : SurvivalAzazelBehaviour { }
internal class AzazelNathanBehaviour : SurvivalAzazelBehaviour { public GameObject dropPlayerCamera; }
internal class AzazelAprilBehaviour : SurvivalAzazelBehaviour { }
internal class AzazelKaiBehaviour : SurvivalAzazelBehaviour { }
internal class AzazelZaraBehaviour : SurvivalAzazelBehaviour
{
    public Avatar humanAvatar = new() { name = "AzazelZaraHumanAvatar" };
    public GameObject humanForm = new();
    public SkinnedMeshRenderer[] santaHatRenderers = [];
}
internal class PurgatoryGhostBehaviour : Behaviour { public Animator m_Animator { get; set; } }
internal class CorpseBehaviour : Behaviour { public Animator m_Animator { get; set; } }
internal class PurgatoryCorpseBehaviour : Behaviour { public Animator m_Animator { get; set; } }
internal class DollBehaviour : Behaviour
{
    public Animator animator = new();
    public SkinnedMeshRenderer[] BodyRenderers = [new()], HeadRenderers = [new()];
    public MeshRenderer[] EyeRenderers = [new()];
}
internal class SurvivalDemonBehaviour : Behaviour
{
    public Rigidbody[] rigRigidbodies = [];
    public Animator animator = new();
    public SkinnedMeshRenderer[] bodyRenderers = [new()], eyesRenderers = [];
    public MeshRenderer horn1Renderer = new(), horn2Renderer = new();
}
internal class SurvivalLobbyController : Behaviour { public bool m_SurvivalPlayer => true; }
internal class JumpScare : Behaviour { }
internal class Survival : Behaviour
{
    public Light m_EmoteLight { get; set; }
    public GameObject m_Azazel;
    public GameObject m_activeEnding { get; set; }
    public GameObject m_failEnding1, m_failEnding2, m_failEnding3, m_winEnding, m_winEndingDialogue;
    public bool m_startingToPlayFailEnding;
    public Camera m_endingCamera;
    public UnityEngine.Playables.PlayableDirector m_IntroDirector;
    public ManorDeadRealmTrigger ManorDeadRealmTrigger;
    public bool Scare;
    public bool IsJumpScarePlaying() => Scare;
    public bool m_endingPlaying => m_activeEnding;
    public JumpScare[] azazelJumpScares = [], crawlerJumpScares = [], hidingJumpScares = [];
    public Survival m_AnnaIntro { get; set; }
    public Survival m_MollyIntro { get; set; }
    public Survival m_TownIntro { get; set; }
    public Survival m_SlaughterhouseIntro { get; set; }
    public Survival m_ManorIntro { get; set; }
    public Survival m_CarnivalIntro { get; set; }
    public GameObject introAnna { get; set; }
    public GameObject m_Molly { get; set; }
    public GameObject m_Inmate { get; set; }
    public GameObject m_SaloonGhost { get; set; }
    public GameObject m_IntroNathan { get; set; }
    public GameObject m_IntroApril { get; set; }
    public GameObject m_IntroKai { get; set; }
}

namespace Devour.VRMAvatarMod
{
    internal static class Plugin
    {
        public static MonsterOutfits Monsters { get; set; } = new("studio.test", "studio.test");
        public static TestLogger Logger { get; } = new();
        public static class CameraDistance { public static float Value = Rendering.ThirdPerson.DefaultDistance; }
        public static class NightFill { public static float Value = .08f; }
        internal class TestLogger
        {
            public void LogInfo(string message) { }
            public void LogWarning(string message) { }
            public void LogError(Exception error) => throw new Exception("Unexpected camera error", error);
        }
    }
}

namespace Devour.VRMAvatarMod.Multiplayer
{
    internal static class BoltChannel
    {
        public static Action<nint, uint, byte[]> GripSender;
        public static void SendGrip(nint peer, uint id, byte[] frame)
        {
            if (GripSender == null) throw new Exception("Unexpected send");
            GripSender(peer, id, frame);
        }
        private static readonly AvatarProtocol Room = new(true, Guid.NewGuid());
        private static readonly AvatarProtocol Guest = new(false, Room.Session);
        public static bool Second;
        public static AvatarProtocol Tick(float now, string active, CharacterLoader[] players, CharacterLoader local, MonsterOutfits outfits)
        {
            if (Second) Guest.ClientTick(8, active, now, (_, bytes) => Room.Receive(2, bytes, now, 2));
            else if (Room.MemberCount > 0) Room.Forget(2);
            Room.HostTick(new HashSet<nint> { 2 }, new Dictionary<ulong, nint> { [1] = 0, [9] = 2 }, active, default, now, (_, _) => { });
            return Room;
        }
    }
}

namespace Devour.VRMAvatarMod.Rendering
{
    internal sealed class DollHeadView(GameObject root, ModelAssets assets, bool[][] masks) : IDisposable
    {
        public static readonly List<GameObject> Loose = new();
        public static readonly HashSet<GameObject> Visible = new();
        public static IEnumerable<GameObject> Roots() => Loose;
        public void Animate()
        {
            if (assets.IsUsable && masks != null && root.activeInHierarchy) Visible.Add(root);
            else Visible.Remove(root);
        }
        public void Dispose() => Visible.Remove(root);
    }
    internal sealed class ModelAssets : IDisposable
    {
        public static int Created;
        public ModelAssets(Model model) { Created++; }
        public bool IsUsable { get; private set; } = true;
        public void Dispose() => IsUsable = false;
    }
    internal sealed class GameVoice
    {
        public VoiceFrame Read(CharacterLoader player, bool reset) => new(Preset.Aa, 1);
    }

    internal sealed class AvatarView : IDisposable
    {
        private readonly Animator rig;
        public AvatarView(CharacterLoader player, ModelAssets assets) : this(player.animator, player.skinnedMeshRenderers, assets) { }
        public AvatarView(Animator rig, SkinnedMeshRenderer[] skins, ModelAssets assets,
            bool sceneBody = false, Renderer[] accessories = null, SkinnedMeshRenderer[] monsterParts = null,
            HumanoidRig? skeleton = null, DollBehaviour doll = null)
        {
            this.rig = rig;
            rig.Skeleton = skeleton;
            rig.BoundParts = skins.Cast<Renderer>().Concat(accessories ?? []).ToArray();
            if (++rig.Attempts <= rig.Failures) throw new InvalidOperationException("Transient bind failure");
        }
        public bool Matches(CharacterLoader player) => player.animator == rig;
        public bool SameRig(CharacterLoader player) => player.animator == rig;
        public int AvatarLayer => rig.Visible ? 9 : -1;
        public void Animate(bool show, bool grabbed = false, bool refreshingOutfit = false,
            PlayerFace expression = PlayerFace.Normal, CharacterLoader speaker = null)
        {
            rig.Visible = show;
            rig.Expression = expression;
            rig.Speaker = speaker;
        }
        public void Hide() => rig.Visible = false;
        public void Dispose() => Hide();
    }
}
