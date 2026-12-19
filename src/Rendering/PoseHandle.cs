// SPDX-License-Identifier: AGPL-3.0-only
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppInterop.Runtime.InteropTypes.Fields;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.Rendering;

// Unity 2022.3's HumanPoseHandler has a single IntPtr instance field.
// DEVOUR strips its managed class. Keep the owner on the IL2CPP heap.
public sealed class PoseOwner : Il2CppSystem.Object
{
    public Il2CppValueField<IntPtr> m_Ptr;
    public PoseOwner(IntPtr ptr) : base(ptr) { }
    public PoseOwner() : base(ClassInjector.DerivedConstructorPointer<PoseOwner>()) =>
        ClassInjector.DerivedConstructorBody(this);
}

internal sealed class PoseHandle : IDisposable
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr BuildFn(IntPtr root, IntPtr description);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr CreateFn(IntPtr avatar, IntPtr root);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DestroyFn(IntPtr ptr);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PoseFn(IntPtr owner, ref Vector3 body, ref Quaternion rotation, IntPtr muscles);

    private static T Resolve<T>(string method) where T : Delegate
    {
        var ptr = IL2CPP.il2cpp_resolve_icall("UnityEngine." + method);
        if (ptr == IntPtr.Zero) throw new MissingMethodException(method);
        return Marshal.GetDelegateForFunctionPointer<T>(ptr);
    }

    private static readonly BuildFn BuildAvatar = Resolve<BuildFn>("AvatarBuilder::BuildHumanAvatarInternal_Injected");
    private static readonly CreateFn Create = Resolve<CreateFn>("HumanPoseHandler::Internal_CreateFromRoot");
    private static readonly DestroyFn Destroy = Resolve<DestroyFn>("HumanPoseHandler::Internal_Destroy");
    private static readonly PoseFn Read = Resolve<PoseFn>("HumanPoseHandler::GetHumanPose");
    private static readonly PoseFn Write = Resolve<PoseFn>("HumanPoseHandler::SetHumanPose");

    static PoseHandle()
    {
        if (IntPtr.Size != 8 || !Application.unityVersion.StartsWith("2022.3.", StringComparison.Ordinal))
            throw new PlatformNotSupportedException("This Humanoid binding requires Unity 2022.3 x64.");
        ClassInjector.RegisterTypeInIl2Cpp<PoseOwner>();
        var klass = Il2CppClassPointerStore<PoseOwner>.NativeClassPtr;
        var field = IL2CPP.il2cpp_class_get_field_from_name(klass, nameof(PoseOwner.m_Ptr));
        if (field == IntPtr.Zero || IL2CPP.il2cpp_field_get_offset(field) != 2 * IntPtr.Size)
            throw new InvalidOperationException("Unexpected Humanoid pose owner layout.");
    }

    public static Avatar Build(GameObject root, HumanDescription description)
    {
        // The injected method takes a reference to the value, not a reference to its box.
        var ptr = BuildAvatar(root.Pointer, IL2CPP.il2cpp_object_unbox(description.Pointer));
        GC.KeepAlive(description);
        if (ptr == IntPtr.Zero) throw new InvalidDataException("Unity rejected the human description.");
        var avatar = new Avatar(ptr);
        if (avatar.isValid && avatar.isHuman) return avatar;
        Object.Destroy(avatar);
        throw new InvalidDataException("Unity could not build a valid humanoid avatar.");
    }

    private readonly PoseOwner owner = new();
    public PoseHandle(Avatar avatar, Transform root)
    {
        if (!avatar || !avatar.isValid || !avatar.isHuman || !root) throw new InvalidDataException("Invalid pose source.");
        var ptr = Create(avatar.Pointer, root.Pointer);
        if (ptr == IntPtr.Zero) throw new InvalidOperationException("Cannot create Unity HumanPoseHandler.");
        owner.m_Ptr.Value = ptr;
    }

    public void Get(ref Vector3 body, ref Quaternion rotation, Il2CppStructArray<float> muscles)
        => Transfer(Read, ref body, ref rotation, muscles);
    public void Set(ref Vector3 body, ref Quaternion rotation, Il2CppStructArray<float> muscles)
        => Transfer(Write, ref body, ref rotation, muscles);

    private void Transfer(PoseFn call, ref Vector3 body, ref Quaternion rotation, Il2CppStructArray<float> muscles)
    {
        if (owner.m_Ptr.Value == IntPtr.Zero) throw new ObjectDisposedException(nameof(PoseHandle));
        if (muscles.Length != HumanTrait.MuscleCount) throw new ArgumentException("Invalid muscle buffer.");
        call(owner.Pointer, ref body, ref rotation, muscles.Pointer);
        GC.KeepAlive(owner);
        GC.KeepAlive(muscles);
    }

    public void Dispose()
    {
        var ptr = owner.m_Ptr.Value;
        if (ptr == IntPtr.Zero) return;
        owner.m_Ptr.Value = IntPtr.Zero;
        Destroy(ptr);
    }
}
