// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Rendering;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Devour.VRMAvatarMod.UI;

// A private set, active only for a manual camera pass. No game character,
// camera mask, ambient settings, equipment or network state is modified.
internal sealed class PreviewStage : IDisposable
{
    private const int Layer = 31;
    private readonly GameObject stage;
    private readonly Camera camera;
    private readonly RenderTexture texture;
    private readonly Transform pivot, body, chest;
    private IdlePreview idle;
    private StockPreview stock;
    private readonly Transform[] nodes;
    private readonly Transform hip, left, right;
    private readonly Quaternion standingYaw, leftRest, rightRest;
    private readonly SpringPlayer springs;
    private PreviewClock clock;
    private IEnumerator<string> preparing;
    private bool playing;
    public bool Preparing => preparing != null;
    private Avatar avatar;
    private PoseHandle writer;
    private readonly Transform[] joints;
    private float frameSize, frameCenter;
    public bool MotionFailed { get; private set; }
    private readonly Quaternion rest;
    private readonly FacePlayer face = new();
    private readonly ModelAssets assets;
    private float yaw, zoom = 1, nextFrame;
    private readonly RawImage output;
    private readonly SpringPointer pointer = new();
    private Vector2 last;
    private bool dragging, transferred;

    public PreviewStage(RawImage output, Model model)
    {
        this.output = output;
        stage = new GameObject("VRM fitting room");
        stage.SetActive(false);
        try
        {
            stage.transform.position = new Vector3(0, 2500, 0);
            pivot = Child("Turntable");
            if (model != null)
            {
                assets = new ModelAssets(model);
                body = Child("Model");
                body.SetParent(pivot, false);
                var (transforms, bones, height) = assets.Instantiate(body, Layer, face, null);
                nodes = transforms;
                hip = bones[BoneSlot.Hips];
                joints = bones.Where(p => p.Key < BoneSlot.LeftHandThumb1).Select(p => p.Value).ToArray();
                if (!float.IsFinite(height) || height <= 0) throw new InvalidDataException("Invalid model height");
                pivot.localScale = Vector3.one * (1.8f / height);
                if (assets.Springs is { Segments.Length: > 0 } rig)
                    springs = new SpringPlayer(rig, nodes, Mathf.Abs(body.lossyScale.x));
                left = bones[BoneSlot.LeftArm];
                right = bones[BoneSlot.RightArm];
                var across = (right.position - left.position).normalized;
                var forward = Vector3.Cross(across, Vector3.up).normalized;
                if (forward.sqrMagnitude < .5f) throw new InvalidDataException("Invalid shoulder axis");
                // Relax the imported T-pose without relying on a map-specific controller.
                void Relax(Transform arm, Transform elbow, float side)
                {
                    var direction = Vector3.down + across * side * .31f + forward * .07f;
                    arm.rotation = Quaternion.FromToRotation(elbow.position - arm.position, direction) * arm.rotation;
                }
                Relax(left, bones[BoneSlot.LeftForeArm], -1);
                Relax(right, bones[BoneSlot.RightForeArm], 1);
                chest = bones.GetValueOrDefault(BoneSlot.Chest) ?? bones[BoneSlot.Spine];
                rest = chest.localRotation;
                float idleYaw = -Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
                standingYaw = body.localRotation = Quaternion.Euler(0, idleYaw, 0);
                leftRest = left.localRotation;
                rightRest = right.localRotation;
            }
            texture = new RenderTexture(768, 1024, 24, RenderTextureFormat.ARGB32);
            if (!texture.Create()) throw new InvalidOperationException("Could not create the preview surface");
            camera = Child("Preview").gameObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.cullingMask = 1 << Layer;
            camera.nearClipPlane = .05f;
            camera.farClipPlane = 10;
            camera.useOcclusionCulling = false;
            camera.orthographic = true;
            camera.aspect = .75f;
            camera.transform.localRotation = Quaternion.Euler(0, 180, 0);
            camera.targetTexture = texture;
            LightAt(new(-1.2f, 2.1f, 1.7f), new(1f, .90f, .82f), 2.3f);
            LightAt(new(1.4f, 1.8f, -.8f), new(.74f, .83f, 1), 1.8f);
            if (assets != null) Draw();
            output.texture = texture;
            output.enabled = assets != null;
        }
        catch { Dispose(); throw; }
    }

    private Transform Child(string name)
    {
        var node = new GameObject(name);
        node.layer = Layer;
        node.transform.SetParent(stage.transform, false);
        return node.transform;
    }

    private void LightAt(Vector3 position, Color color, float intensity)
    {
        var light = Child("Studio").gameObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.cullingMask = 1 << Layer;
        light.transform.localPosition = position;
        light.range = 5;
        light.color = color;
        light.intensity = intensity;
    }

    // Session.Wear takes ownership even when creating the live view fails.
    public void Equip(Session session, Details info)
    {
        if (transferred) throw new InvalidOperationException("Preview already equipped.");
        transferred = true;
        session.Wear(info, assets);
    }

    public void SetPose(IdleProfile? profile)
    {
        pointer.Clear();
        MotionFailed = false;
        nextFrame = 0;
        if (profile == null)
        {
            if (Preparing) DropSource();
            if (playing) Stand();
            return;
        }
        if (idle?.Profile == profile)
        {
            if (!playing && !Preparing) Play();
            return;
        }
        DropSource();
        if (playing) Stand();
        idle = new IdlePreview(profile.Value);
        preparing = Prepare();
    }

    private IEnumerator<string> Prepare()
    {
        // Start the asynchronous resource request first. Build our target
        // once, independently of the selected source character.
        if (assets == null) stock = new StockPreview(Layer);
        using var steps = idle.Prepare(stock);
        bool pending = steps.MoveNext();
        yield return "request";
        if (assets != null && writer == null)
        {
            BindTarget();
            yield return "bind VRM";
        }
        while (pending)
        {
            pending = steps.MoveNext();
            if (pending) yield return steps.Current;
        }
        yield return "animation graph";
    }

    private void BindTarget()
    {
        // AvatarBuilder needs the original T-pose and an isolated, unit-scale root.
        // Keep all meshes, materials, morphs and spring chains on the same instance.
        body.gameObject.SetActive(false);
        body.SetParent(null, false);
        try
        {
            body.localRotation = Quaternion.identity;
            assets.RestoreBindPose(nodes);
            avatar = PoseHandle.Build(body.gameObject, AvatarDefinition.Describe(body, nodes, assets.Parts));
            avatar.hideFlags |= HideFlags.DontUnloadUnusedAsset;
            writer = new PoseHandle(avatar, body);
        }
        finally
        {
            body.SetParent(pivot, false);
            body.gameObject.SetActive(true);
            Stand();
        }
    }

    private void Play()
    {
        frameSize = 0;
        playing = true;
        if (assets != null) body.localRotation = Quaternion.identity;
        clock = default;
        nextFrame = 0;
    }

    private void Stand()
    {
        playing = false;
        if (assets == null) return;
        body.localRotation = standingYaw;
        assets.RestoreBindPose(nodes);
        left.localRotation = leftRest;
        right.localRotation = rightRest;
        clock = default;
        nextFrame = 0;
    }

    private void FailIdle(Exception error)
    {
        DropSource();
        if (playing) Stand();
        if (writer == null && avatar)
        {
            Object.Destroy(avatar);
            avatar = null;
        }
        MotionFailed = true;
        Plugin.Logger.LogWarning("[Idle preview] " + error);
    }

    private void DropSource()
    {
        preparing?.Dispose();
        preparing = null;
        idle?.Dispose();
        idle = null;
        stock?.Dispose();
        stock = null;
        if (assets == null && output) output.enabled = false;
    }

    public void Adjust(float degrees, float scale)
    {
        yaw += degrees;
        zoom = Mathf.Clamp(zoom + scale, .75f, 2.5f);
        nextFrame = 0;
    }

    public void Tick()
    {
        if (preparing != null)
        {
            try
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                if (!preparing.MoveNext())
                {
                    preparing.Dispose();
                    preparing = null;
                    Play();
                }
                if (watch.ElapsedMilliseconds >= 16)
                    Plugin.Logger.LogWarning($"[Idle preview] {idle.Profile.Slot} {preparing?.Current ?? "start"} took {watch.ElapsedMilliseconds} ms");
            }
            catch (Exception error) { FailIdle(error); }
        }
        if (assets == null && !playing) return;
        var point = (Vector2)Input.mousePosition;
        var rect = output.rectTransform;
        var canvas = output.canvas;
        Camera ui = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        bool inside = RectTransformUtility.RectangleContainsScreenPoint(rect, point, ui);
        var bottom = RectTransformUtility.WorldToScreenPoint(ui, rect.TransformPoint(rect.rect.min));
        var top = RectTransformUtility.WorldToScreenPoint(ui, rect.TransformPoint(rect.rect.max));
        pointer.Add(springs);
        bool grabbed = pointer.Tick(camera, new Rect(bottom.x, bottom.y, top.x - bottom.x, top.y - bottom.y), false);
        if (Input.GetMouseButtonDown(0)) dragging = inside && !grabbed;
        if (grabbed) nextFrame = 0;
        if (!Input.GetMouseButton(0)) dragging = false;
        if (dragging && !Input.GetMouseButtonDown(0)) Adjust((point.x - last.x) * .45f, 0);
        if (inside && Input.mouseScrollDelta.y != 0) Adjust(0, Input.mouseScrollDelta.y * .12f);
        last = point;
        if (Time.unscaledTime >= nextFrame) Draw();
    }

    private void Draw()
    {
        var firstFrame = playing && frameSize == 0 ? System.Diagnostics.Stopwatch.StartNew() : null;
        float now = Time.unscaledTime;
        nextFrame = now + 1f / 30;
        pivot.localRotation = Quaternion.Euler(0, yaw, 0);
        if (playing)
        {
            try
            {
                idle.Sample(writer);
                if (stock != null)
                {
                    if (frameSize == 0)
                    {
                        stock.Frame(stage.transform.position);
                        frameSize = 1.04f;
                    }
                    Render(frameSize, .9f);
                    output.enabled = true;
                    return;
                }
            }
            catch (Exception error) { FailIdle(error); }
        }
        if (assets == null) return;
        if (!playing) chest.localRotation = rest * Quaternion.Euler(Mathf.Sin(now * 1.9f) * .85f, 0, 0);
        var (seconds, reset) = clock.Step(now);
        // Run after the final body pose and turntable rotation, before rendering.
        pointer.Apply();
        springs?.Animate(hip.position, seconds, reset);
        face.Animate(null, seconds, reset);
        // Cover the silhouette even for crawling actors. Measure before yaw
        // so turning the preview does not make the camera breathe.
        if (playing)
        {
            float low = float.PositiveInfinity, high = float.NegativeInfinity, radius = 0;
            foreach (var joint in joints)
            {
                var point = joint.position - pivot.position;
                low = Mathf.Min(low, point.y);
                high = Mathf.Max(high, point.y);
                radius = Mathf.Max(radius, Mathf.Sqrt(point.x * point.x + point.z * point.z));
            }
            const float margin = .19f;
            float size = Mathf.Max((high - low) * .5f + margin, (radius + .65f * margin) / camera.aspect);
            if (frameSize == 0) frameCenter = (high + low) * .5f;
            frameSize = Mathf.Max(Mathf.Max(frameSize, size), Mathf.Max(high - frameCenter, frameCenter - low) + margin);
        }
        float extent = playing ? frameSize : 1.04f;
        float center = playing ? frameCenter : .9f;
        Render(extent, center);
        if (playing && firstFrame?.ElapsedMilliseconds >= 16)
            Plugin.Logger.LogWarning($"[Idle preview] {idle.Profile.Slot} first frame took {firstFrame.ElapsedMilliseconds} ms");
    }

    private void Render(float extent, float center)
    {
        camera.orthographicSize = extent / zoom;
        camera.transform.localPosition = new Vector3(0, center + .79f * extent * (1 - 1 / zoom), 3);
        stage.SetActive(true);
        try
        {
            stock?.Show(pivot.localRotation);
            camera.Render();
        }
        finally
        {
            stock?.Hide();
            stage.SetActive(false);
        }
    }

    public void Dispose()
    {
        DropSource();
        writer?.Dispose();
        if (avatar) Object.Destroy(avatar);
        if (output) { output.texture = null; output.enabled = false; }
        if (camera) camera.targetTexture = null;
        if (stage) Object.Destroy(stage);
        if (texture) { texture.Release(); Object.Destroy(texture); }
        if (!transferred) assets?.Dispose();
    }
}
