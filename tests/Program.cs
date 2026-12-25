// SPDX-License-Identifier: AGPL-3.0-only
using Devour.VRMAvatarMod;
using Devour.VRMAvatarMod.Models;
using Devour.VRMAvatarMod.Rendering;
using Devour.VRMAvatarMod.Vrm;

var directory = Path.Combine(Path.GetTempPath(), "Devour.VRMAvatarMod.Tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
int count = 0;
void Require(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    count++;
}
void Reject(Action action, string name)
{
    try { action(); }
    catch (Exception e) when (e is InvalidDataException or IOException or OverflowException or ArgumentException)
    { count++; return; }
    throw new Exception("Accepted invalid " + name);
}

try
{
    PreviewBundleTests.Run(directory, Require, Reject);
    var unitScale = new UnityEngine.Vector3(1, 1, 1);
    var initial = new ScaleSample(unitScale, unitScale, unitScale, unitScale);
    Require(!(initial with { World = new(1, .9999f, 1) }).ChangedFrom(initial), "ignore scale jitter");
    Require((initial with { World = new(.75f, .75f, .75f) }).ChangedFrom(initial), "detect inherited shrink");
    Require((initial with { Hip = new(1, .5f, 1) }).ChangedFrom(initial), "detect hip scaling");
    Require((initial with { Model = new(1, 1, -1) }).ChangedFrom(initial), "detect model mirror");
    Require((initial with { Local = new(0, 0, 0) }).ChangedFrom(initial), "detect collapsed pose");
    Require(LocalView.CanSwitch(false, true, true, false), "switch view during gameplay");
    Require(!LocalView.CanSwitch(true, true, true, false), "ignore view shortcut in lobby");
    Require(!LocalView.CanSwitch(false, false, true, false), "ignore view shortcut without VRM");
    Require(!LocalView.CanSwitch(false, true, false, false), "ignore view shortcut without gameplay camera");
    Require(!LocalView.CanSwitch(false, true, true, true), "ignore view shortcut while browsing menus");
    FacingLockTests.Run(Require);
    EmoteFillTests.Run(Require);
    SpringTests.Run(Require);
    Require(MouthMotion.Level(false, false, 1) == 0 && MouthMotion.Level(true, true, 1) == 0,
        "no speech when silent or muted");
    Require(MouthMotion.Level(true, false, float.NaN) == 0 && MouthMotion.Level(true, false, .002f) == 0,
        "noise and invalid amplitudes");
    float quiet = MouthMotion.Level(true, false, .02f);
    Require(quiet > 0 && quiet < MouthMotion.Level(true, false, .08f) &&
        MouthMotion.Level(true, false, 2) == 1, "monotonic bounded mouth opening");
    float opening = MouthMotion.Step(0, 1, 1f / 60);
    Require(opening is > 0 and < 1 && MouthMotion.Step(opening, 0, 1f / 60) > 0, "smooth jaw motion");
    Require(Math.Abs(MouthMotion.Step(opening, 1, 1f / 60) - MouthMotion.Step(0, 1, 1f / 30)) < .00001f,
        "frame independent jaw motion");
    Require(MouthMotion.Step(1, 0, .5f) == 0, "jaw returns to rest");
    VowelTests.Run(Require);
    var reaction = new FacePlayer();
    var skin = new UnityEngine.SkinnedMeshRenderer();
    var speaker = new CharacterLoader();
    reaction.Add(skin, [new(Preset.Left, 1, false), new(Preset.Right, 1, false),
        new(Preset.Surprised, 1, true), new(Preset.Aa, 1, false)]);
    reaction.Animate(speaker, .1f, true, PlayerFace.Frightened);
    Require(skin.Weights[2] == 100 && skin.Weights[3] > 0, "frightened victim keeps speech");
    reaction.Animate(speaker, 0, false, PlayerFace.Closed);
    Require(skin.Weights[0] == 100 && skin.Weights[1] == 100 && skin.Weights[2] == 0 &&
        skin.Weights[3] == 0, "execution immediately closes eyes and stops speech");
    reaction.Animate(speaker, 6, false, PlayerFace.Closed);
    Require(skin.Weights[0] == 100 && skin.Weights[3] == 0, "no blink or voice during defeat");
    reaction.Animate(speaker, .1f, false);
    Require(skin.Weights[0] == 0 && skin.Weights[1] == 0 && skin.Weights[2] == 0 &&
        skin.Weights[3] > 0, "ordinary face resumes after execution");
    reaction.Animate(null, 0, true, PlayerFace.Normal, 2.6f);
    Require(skin.Weights[0] > 99, "seek into blink");
    reaction.Animate(null, 5, false, PlayerFace.Normal, 2.6f);
    Require(skin.Weights[0] > 99, "paused blink remains stable");
    reaction.Animate(null, 0, false, PlayerFace.Normal, 0);
    Require(skin.Weights[0] == 0, "rewind opens eyes");
    foreach (string avatar in new[] { "AnnaNewAvatar", "AzazelMollyAvatar", "AzazelZaraHumanAvatar",
        "SamLeatherJacketAvatar", "AzazelNathanAvatar", "AzazelAprilAvatar", "AzazelKaiAvatar" })
    {
        Require(MonsterSceneRole.Identify(avatar, true) == MonsterRole.Boss, "cinematic boss " + avatar);
        Require(MonsterSceneRole.Identify(avatar, false) == MonsterRole.None, "nonhumanoid " + avatar);
    }
    foreach (string avatar in new[] { "CultistNewAvatar", "CultistLightAvatar", "GhostAvatar", "InmateLPAvatar" })
        Require(MonsterSceneRole.Identify(avatar, true) == MonsterRole.Demon, "cinematic minion " + avatar);
    foreach (string avatar in new[] { "AnnaRobeAvatar", "SamRobeAvatar", "AzazelZaraSpiderAvatar",
        "GiantSpiderAvatar", "BoarAvatar", "SK_CrowAvatar", "SK_Monkey_01Avatar", "Unknown" })
        Require(MonsterSceneRole.Identify(avatar, true) == MonsterRole.None, "preserve scene actor " + avatar);
    Require(MonsterSceneRole.IsAccessory("Group15835") && MonsterSceneRole.IsAccessory("Group15836") &&
        MonsterSceneRole.IsAccessory("AzazelNathanMask"), "hide horns and mask");
    Require(!MonsterSceneRole.IsAccessory("scissors") && !MonsterSceneRole.IsAccessory("SM_Machete_01") &&
        !MonsterSceneRole.IsAccessory("SM_RitualBook_01_Cover_LOD0"), "preserve cinematic props");
    foreach (bool thirdPerson in new[] { false, true })
    {
        var normal = new LocalView(thirdPerson, thirdPerson);
        Require(LocalView.Select(false, true, false, thirdPerson, true) == normal, "normal camera");
        foreach (bool camera in new[] { false, true })
            Require(LocalView.Select(false, true, true, thirdPerson, camera) == new LocalView(true, thirdPerson && camera),
                "emotes keep native framing unless F5 is active");
        Require(LocalView.Select(false, true, false, thirdPerson, true) == normal, "return from emote");
        Require(LocalView.Select(false, true, false, !thirdPerson, true) == new LocalView(!thirdPerson, !thirdPerson), "third person changed during emote");
        Require(LocalView.Select(false, false, true, thirdPerson, true) == default, "lost character");
        Require(LocalView.Select(false, true, false, thirdPerson, false) == default, "inactive gameplay camera");
        Require(LocalView.Select(true, true, false, thirdPerson, false) == new LocalView(true, false), "lobby unchanged");
    }
    SessionHelpers.instance.vrMode = true;
    Require(!LocalView.CanSwitch(false, true, true, false), "VR blocks camera keys");
    Require(LocalView.Select(false, true, false, true, true) == default, "saved desktop preference ignored in VR");
    Require(LocalView.Select(false, true, true, true, true) == new LocalView(true, false), "native VR emote");
    Require(LocalView.Select(true, true, false, true, true) == new LocalView(true, false), "VR lobby unaffected");
    SessionHelpers.instance.vrMode = false;
    Require(LocalView.Select(false, true, false, true, true).OffsetCamera, "resume desktop preference");
    ViewTests.Run(Require);
    (nint State, int Connection)[] players = [(11, 0), (12, 7), (13, 8)];
    Require(BodyIdentity.Match(players, 12, 7) == 1, "scene exact state");
    Require(BodyIdentity.Match(players, 22, 8) == 2, "scene recreated state");
    Require(BodyIdentity.Match(players, 21, 0) == 0, "host scene state");
    Require(BodyIdentity.Match(players, 24, 9) == -1, "unknown player");
    Require(BodyIdentity.Match([(1, 7), (2, 7)], 4, 7) == -1, "ambiguous scene ownership");
    Require(BodyIdentity.Match([(1, 7), (2, 7)], 2, 7) == 1, "state disambiguates outfit");
    Require(BodyIdentity.Match([], 0, -1) == -1, "no scene participants");
    Require(Finish.DepthQueue(true, 2501) == 2500, "depth fix on");
    Require(Finish.DepthQueue(false, 2501) == 2501, "depth fix off restores blend queue");
    Require(new[] { true, false, true, false }.Select(on => Finish.DepthQueue(on, 2501))
        .SequenceEqual(new[] { 2500, 2501, 2500, 2501 }), "toggle uses immutable original");
    Require(new[] { 2000, 2450, 2500, 2502, 3000 }.All(q => Finish.DepthQueue(true, q) == q &&
        Finish.DepthQueue(false, q) == q), "unrelated queues untouched");
    var hair = new Finish { Texture = 0, Color = [1,1,1,1], Mode = SurfaceMode.Transparent, TransparentWithZWrite = true };
    Require(hair.SampleDepthCoverage, "depth-writing blend eligible");
    hair.RenderQueueOffset = 1;
    Require(!hair.SampleDepthCoverage, "ordered transparent layers keep their queue");
    hair.RenderQueueOffset = 0;
    hair.Mode = SurfaceMode.Opaque;
    Require(!hair.SampleDepthCoverage, "opaque accessories unchanged");
    hair.Mode = SurfaceMode.Cutout;
    Require(!hair.SampleDepthCoverage, "existing cutouts unchanged");
    hair.Mode = SurfaceMode.Transparent;
    hair.TransparentWithZWrite = false;
    Require(!hair.SampleDepthCoverage, "non-depth blend unchanged");
    hair.TransparentWithZWrite = true;
    hair.Color[3] = .4f;
    Require(!hair.SampleDepthCoverage, "tinted transparency unchanged");
    Require(!Finish.MostlyOpaque(16,16,(x,y) => x < 12 ? .2f : 1), "face overlay excluded");
    Require(Finish.MostlyOpaque(10,1,(x,y) => x > 0 ? 1 : 0), "cutout boundary");
    Require(!Finish.MostlyOpaque(10,1,(x,y) => x > 1 ? 1 : 0), "below coverage boundary");
    int samples = 0;
    Require(Finish.MostlyOpaque(4095, 1025, (x,y) => { samples++; return x < 4095 && y < 1025 ? 1 : 0; })
        && samples == 256, "bounded alpha sampling");
    const string modelId = "studio.test";
    TestFixture(VrmFixture.Create());
    var section = new Section { Triangles = [0, 1, 2, 1, 3, 2] };
    Require(Geometry.Indices(section, false) == section.Triangles, "single-sided indices");
    Require(Geometry.Indices(section, true).SequenceEqual(new[] { 0, 1, 2, 1, 3, 2, 0, 2, 1, 1, 2, 3 }),
        "reverse only the additional faces");
    var previewClock = new Devour.VRMAvatarMod.UI.PreviewClock();
    var firstPreview = previewClock.Step(12);
    Require(firstPreview.Reset && firstPreview.Seconds > 0, "initialize preview without inherited movement");
    Require(previewClock.Step(12) == (0f, false), "same-frame redraw does not advance inertia");
    var advancing = previewClock.Step(12 + 1f / 30);
    Require(!advancing.Reset && MathF.Abs(advancing.Seconds - 1f / 30) < .00001f, "use elapsed unscaled render time");
    var dragTick = previewClock.Step(12 + 1f / 30 + 1f / 144);
    Require(!dragTick.Reset && MathF.Abs(dragTick.Seconds - 1f / 144) < .00001f, "mouse drag timing");
    Require(previewClock.Step(12.14f) == (.05f, false), "limit long physics steps");
    Require(previewClock.Step(13).Reset && previewClock.Step(1).Reset, "reset on stalls or clock reversal");
    previewClock = default;
    Require(previewClock.Step(1.01f).Reset, "clear inertia when changing pose");

    var obstacle = new SpringObstacle(System.Numerics.Vector3.Zero, System.Numerics.Vector3.UnitY, .5f);
    var point = obstacle.Push(new(.1f, .4f, 0), .1f, System.Numerics.Vector3.UnitX);
    Require(MathF.Abs(point.X - .6f) < .0001f && point.Y == .4f, "spring capsule contact");
    var joint = new SpringSegment(1, 2, -1, .05f, 2, .5f, new(0, -.2f, 0), []);
    var current = System.Numerics.Vector3.UnitY;
    var previous = current - new System.Numerics.Vector3(.01f, 0, 0);
    for (int i = 0; i < 240; i++)
    {
        var next = SpringSolver.Step(joint, default, System.Numerics.Vector3.UnitY, 1,
            previous, current, 1f / 60, 1f / 60, 1, []);
        if (Math.Abs(next.Length() - 1) > .00001f || !float.IsFinite(next.Length()))
            throw new Exception("Unstable spring simulation");
        (previous, current) = (current, next);
    }
    Require(current.Y > .99f, "spring returns to rest after 240 steps");
    var sample = new Model
    {
        Nodes = [new() { Parent = -1 }, new() { BoneSlot = BoneSlot.Head }, new() { Parent = 1 }],
        Groups = [
            new() { Bones = [0, 1, 2], Counts = [1, 1, 2, 1],
                Weights = [new() { Weight = 1 }, new() { Index = 1, Weight = 1 },
                    new() { Index = 1, Weight = .3f }, new() { Index = 2, Weight = .7f }, new() { Index = 2, Weight = 1 }] },
            new() { Node = 2, Bones = [], Vertices = new float[9] },
            new() { Node = 0, Bones = [], Vertices = new float[9] }
        ]
    };
    var masks = DollGeometry.Masks(sample);
    Require(masks[0].SequenceEqual(new[] { false, true, true, true }) && masks[1].All(x => x) && masks[2] == null,
        "head and rigid child meshes exclude torso");
    var kept = new Dictionary<int, int>();
    Require(DollGeometry.Cut(masks[0], [0, 1, 2, 2, 3, 1], kept).SequenceEqual(new[] { 0, 1, 2 }) &&
        !kept.ContainsKey(0) && DollGeometry.Cut(masks[0], [1, 3, 2], kept).SequenceEqual(new[] { 2, 1, 0 }),
        "detached head drops neck seams and preserves material section indexing");
    foreach (var path in args)
    {
        using var stream = File.OpenRead(path);
        var avatar = VrmFile.Read(stream);
        Console.WriteLine("Expressions: " + string.Join(", ", avatar.Groups.SelectMany(g => g.Shapes).Select(s => s.Key).Distinct()));
        var headMasks = DollGeometry.Masks(avatar);
        int triangles = 0;
        for (int i = 0; i < avatar.Groups.Length; i++)
        {
            if (headMasks[i] is not { } mask) continue;
            var selected = new Dictionary<int, int>();
            foreach (var submesh in avatar.Groups[i].Sections)
                triangles += DollGeometry.Cut(mask, submesh.Triangles, selected).Length / 3;
        }
        Require(triangles > 0 && triangles < avatar.Info.Triangles, "detachable head subset");
        Console.WriteLine($"Head triangles: {triangles}");
        Require(avatar.Groups.Any(g => g.Bones.Length >= ModelChecks.Required.Length), "humanoid skin");
        Console.WriteLine($"{avatar.Info.Name}: {avatar.Nodes.Length} nodes, {avatar.Info.Triangles} triangles, {avatar.Info.Draws} draws, {avatar.Springs?.Segments.Length ?? 0} spring segments.");
    }

    void TestFixture(byte[] bytes)
    {
        var model = VrmFile.Read(new MemoryStream(bytes));
        var bareId = "vrm." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
        Require(model.Info.Id == bareId && model.Groups.Length > 0 && model.Info.Triangles > 0, "bare model");
        Require(model.Groups.Any(g => g.Bones.Length > 0 && g.Weights.Length > 0), "skinned model");
        string folder = ModInfo.ModelDirectory(directory);
        Require(folder == Path.Combine(directory, "DEVOUR-VRMAvatarMod", "Models"), "game-root model location");
        Require(Catalog.Scan(folder).Models.Count == 0 && Directory.Exists(folder), "create empty model directory on first scan");
        string file = Path.Combine(folder, "item.vrm");
        File.WriteAllBytes(file, bytes);
        Require(Catalog.Scan(folder).Find(bareId)?.Info.Name == model.Info.Name, "identity independent of filename");
        string metadata = Path.Combine(folder, "avatar.json");
        File.WriteAllText(metadata, """{"id":"studio.test","model":"item.vrm"}""");
        var catalog = Catalog.Scan(folder);
        ModelSelectionTests.Run(catalog, Require);
        SyncTests.Run(catalog, Require);
        SceneTests.Run(catalog, Require);
        var entry = catalog.Find("studio.test");
        Require(entry?.Load().Info.Id == "studio.test", "explicit package ID");
        File.WriteAllText(metadata, """{"id":"studio.updated"}""");
        Reject(() => entry.Load(), "different ID after scan");
        Require(Catalog.Scan(folder).Find("studio.updated") != null, "single model in folder");
        File.WriteAllText(metadata, """{"id":"studio.test","model":"../item.vrm"}""");
        Require(Catalog.Scan(folder).Issues.Count == 1, "no cross-directory model reference");
        File.WriteAllText(metadata, """{"id":"studio.test"}""");
        File.WriteAllBytes(Path.Combine(directory, "bad.vrm"), new byte[32]);
        var scan = Catalog.Scan(directory);
        Require(scan.Has(modelId) && scan.Issues.Count == 1, "bad file isolation");
        string duplicate = Path.Combine(directory, "duplicate");
        Directory.CreateDirectory(duplicate);
        File.Copy(file, Path.Combine(duplicate, "copy.vrm"));
        File.Copy(metadata, Path.Combine(duplicate, "avatar.json"));
        scan = Catalog.Scan(directory);
        Require(!scan.Has(modelId) && scan.Conflicts.Contains(modelId), "duplicate ID not selected");
        foreach (int end in new[] { 0, 19, 31, 45, bytes.Length / 2, bytes.Length - 1 })
            Reject(() => VrmFile.Read(new MemoryStream(bytes, 0, end)), "truncated GLB");
        var bad = (byte[])bytes.Clone();
        bad[0] = 0;
        Reject(() => VrmFile.Read(new MemoryStream(bad)), "magic");
        Reject(() => VrmFile.Read(new MemoryStream(bytes), "file/path"), "manifest ID");
        CheckGlb(bytes);
        var group = model.Groups.Single();
        Require(model.Info is { Triangles: 1, Draws: 1, Portrait.Width: 1 }, "embedded metadata");
        Require(model.Maps.Single() is { Width: 1, Height: 1 }, "embedded texture");
        Require(model.Materials.Single() is { Mode: SurfaceMode.Cutout, DoubleSided: true, Texture: 0 }, "material");
        Require(group.Vertices[3] == -1 && group.UV[1] == 1 && group.UV[5] == 0, "mirror X and flip UV");
        Require(group.Sections.Single().Triangles.SequenceEqual(new[] { 0, 2, 1 }), "triangle winding");
        Require(group.InverseBind[28] == .25f && group.InverseBind[29] == -1, "bind transform");
        Require(group.Counts.All(c => c == 2) && group.Weights[0].Index == 1 &&
            Math.Abs(group.Weights[0].Weight - .8f) < .0001f, "sorted normalized skin weights");
        Require(model.Nodes[group.Bones[1]].Pose[0] == -.25f, "scene transform");
        Require(model.Nodes.Where(n => n.BoneSlot >= BoneSlot.LeftHandThumb1).Select(n => n.BoneSlot)
            .SequenceEqual(new[] { BoneSlot.LeftHandPinky1, BoneSlot.RightHandThumb1,
                BoneSlot.RightHandThumb2, BoneSlot.RightHandThumb3 }), "optional little finger and VRM 1.0 thumb chain");
    }

    void CheckGlb(byte[] bytes)
    {
        int length = BitConverter.ToInt32(bytes, 12);
        Model Changed(Action<System.Text.Json.Nodes.JsonNode> change)
        {
            var json = System.Text.Json.Nodes.JsonNode.Parse(bytes.AsSpan(20, length));
            change(json);
            var replacement = System.Text.Encoding.UTF8.GetBytes(json.ToJsonString());
            using var output = new MemoryStream();
            output.Write(bytes, 0, 12);
            int len = (replacement.Length + 3) & ~3;
            output.Write(BitConverter.GetBytes(len));
            output.Write(bytes, 16, 4);
            output.Write(replacement);
            while (output.Position % 4 != 0) output.WriteByte(32);
            output.Write(bytes, 20 + length, bytes.Length - 20 - length);
            output.Position = 8;
            output.Write(BitConverter.GetBytes(checked((int)output.Length)));
            return VrmFile.Read(output, "studio.test");
        }
        void Bad(Action<System.Text.Json.Nodes.JsonNode> change, string name) => Reject(() => Changed(change), name);
        void AddFace(System.Text.Json.Nodes.JsonNode j)
        {
            j["extensions"]["VRMC_vrm"]["expressions"] = System.Text.Json.Nodes.JsonNode.Parse("""
                {"preset":{"blink":{"isBinary":true,"morphTargetBinds":[{"node":15,"index":0,"weight":0.75}]},
                           "aa":{"morphTargetBinds":[{"node":15,"index":1,"weight":1}]}}}
                """);
            j["meshes"][0]["primitives"][0]["targets"] = System.Text.Json.Nodes.JsonNode.Parse(
                """[{"POSITION":7},{"POSITION":0,"NORMAL":1}]""");
            j["accessors"].AsArray().Add(System.Text.Json.Nodes.JsonNode.Parse("""
                {"componentType":5126,"type":"VEC3","count":3,"sparse":{"count":1,
                  "indices":{"bufferView":1,"byteOffset":1,"componentType":5121},"values":{"bufferView":2}}}
                """));
        }
        FaceShape[] Named(string names, string keep = null) => Changed(j =>
        {
            AddFace(j);
            var presets = j["extensions"]["VRMC_vrm"]["expressions"]["preset"].AsObject();
            if (keep != "both")
            {
                if (keep != "blink") presets.Remove("blink");
                if (keep != "aa") presets.Remove("aa");
            }
            j["meshes"][0]["extras"] = new System.Text.Json.Nodes.JsonObject
            {
                ["targetNames"] = System.Text.Json.Nodes.JsonNode.Parse(names)
            };
        }).Groups[0].Shapes;
        Require(Named("""["びっくり","unknown"]""").Single().Key == Preset.Surprised, "MMD surprise");
        var surprise = Changed(j =>
        {
            AddFace(j);
            var presets = j["extensions"]["VRMC_vrm"]["expressions"]["preset"].AsObject();
            presets["surprised"] = presets["blink"].DeepClone();
            presets.Remove("blink");
            j["meshes"][0]["extras"] = System.Text.Json.Nodes.JsonNode.Parse("""{"targetNames":["unused","びっくり"]}""");
        }).Groups[0].Shapes.Single(s => s.Key == Preset.Surprised);
        Require(surprise.Binary && surprise.Weight == .75f, "standard surprise precedes MMD");
        var expressions = Changed(AddFace).Groups[0].Shapes;
        Require(expressions.Length == 2 && expressions[0].Key == Preset.Blink && expressions[0].Binary &&
            expressions[0].Weight == .75f && expressions[0].Positions[3] == -1, "sparse mirrored blink");
        Require(expressions[1].Key == Preset.Aa && expressions[1].Normals != null, "VRM mouth");
        var standard = Named("""["vrc.v_aa","vrc.blink"]""", "both");
        Require(standard.Length == 2 && standard[0].Binary && standard[1].Normals != null,
            "VRM beats named shapes");
        var vrc = Named("""["まばたき","VRC.BLINK"]""");
        Require(vrc.Single().Key == Preset.Blink && vrc[0].Normals != null, "VRC beats MMD blink");
        var vowel = Named("""["あ","vrc.v_aa"]""");
        Require(vowel.Single().Key == Preset.Aa && vowel[0].Normals != null, "one VRC vowel beats MMD");
        var separate = Named("""["い","vrc.v_ou"]""");
        Require(separate.Length == 2 && separate[0].Key == Preset.Ih && separate[1].Key == Preset.Ou,
            "each vowel has its own naming priority");
        var partial = Named("""["vrc.v_e","お"]""", "aa");
        Require(partial.Select(x => x.Key).SequenceEqual(new[] { Preset.Aa, Preset.Ee, Preset.Oh }),
            "partial VRM expression set keeps other named vowels");
        var mmd = Named("""["まばたき","あ"]""");
        Require(mmd.Length == 2 && mmd[0].Key == Preset.Blink && mmd[1].Key == Preset.Aa, "MMD face");
        var mixed = Named("""["まばたき","vrc.v_oh"]""", "blink");
        Require(mixed.Length == 2 && mixed[0].Binary && mixed[1].Key == Preset.Oh, "independent mouth fallback");
        Require(Named("""[null,"unknown","vrc.blink"]""").Length == 0, "skip missing and invalid targets");
        Bad(j => { AddFace(j); j["accessors"][7]["sparse"]["indices"]["byteOffset"] = 3; }, "bad sparse index range");
        Finish Material(string mode, string toon = null) => Changed(j =>
        {
            var m = j["materials"][0];
            m["alphaMode"] = mode;
            if (toon != null)
                m["extensions"] = new System.Text.Json.Nodes.JsonObject
                {
                    ["VRMC_materials_mtoon"] = System.Text.Json.Nodes.JsonNode.Parse(toon)
                };
        }).Materials.Single();
        const string depth = """{"specVersion":"1.0","transparentWithZWrite":true,"renderQueueOffsetNumber":1}""";
        Require(Material("BLEND", depth) is { TransparentWithZWrite: true, RenderQueueOffset: 1,
            Mode: SurfaceMode.Transparent, DoubleSided: true, Texture: 0 }, "MToon depth-writing blend");
        Require(Material("BLEND", """{"transparentWithZWrite":true}""") is
            { TransparentWithZWrite: true, RenderQueueOffset: 0 }, "MToon default depth queue");
        Require(Material("BLEND", """{"renderQueueOffsetNumber":-4}""") is
            { TransparentWithZWrite: false, RenderQueueOffset: -4 }, "MToon regular blend");
        Require(Material("BLEND") is { TransparentWithZWrite: false, RenderQueueOffset: 0 }, "glTF blend defaults");
        Require(Material("BLEND", """{"transparentWithZWrite":true,"renderQueueOffsetNumber":10}""").RenderQueueOffset == 9
            && Material("BLEND", """{"renderQueueOffsetNumber":-10}""").RenderQueueOffset == -9, "MToon queue limits");
        foreach (var mode in new[] { "MASK", "OPAQUE" })
            Require(Material(mode, depth) is { TransparentWithZWrite: false, RenderQueueOffset: 0 }, "ignore blend settings on " + mode);
        Reject(() => Material("BLEND", """{"transparentWithZWrite":"true"}"""), "invalid MToon depth flag");
        void AddSpring(System.Text.Json.Nodes.JsonNode j)
        {
            j["extensions"]["VRMC_springBone"] = System.Text.Json.Nodes.JsonNode.Parse("""
                {"specVersion":"1.0",
                 "colliders":[{"node":0,"shape":{"capsule":{"offset":[1,0,0],"tail":[2,0,0],"radius":0.2}}}],
                 "colliderGroups":[{"colliders":[0]}],
                 "springs":[{"center":0,"joints":[{"node":16},{"node":18}],"colliderGroups":[0]}]}
                """);
        }
        Require(Changed(_ => { }).Springs == null, "no springs without extension");
        var rig = Changed(AddSpring).Springs;
        var segment = rig.Segments.Single();
        Require(segment.Center == 1 && segment.Drag == .5f && segment.Stiffness == 1 &&
            segment.Colliders.Single() == 0 && segment.Head < segment.Tail, "center, defaults and indirect ancestry");
        Require(rig.Colliders[0].Offset.X == -1 && rig.Colliders[0].Tail.X == -2, "spring coordinates mirror X");
        Bad(j => { AddSpring(j); j["extensions"]["VRMC_springBone"]["colliderGroups"][0]["colliders"][0] = 3; }, "invalid collider");
        Bad(j => { AddSpring(j); j["extensions"]["VRMC_springBone"]["springs"][0]["joints"][1]["node"] = 19; }, "unrelated spring bones");
        Bad(j => { AddSpring(j); j["extensions"]["VRMC_springBone"]["springs"][0]["joints"][0]["dragForce"] = 2; }, "invalid drag");
        Bad(j => j["extensions"]["VRMC_vrm"]["specVersion"] = "0.0", "non-1.0");
        Bad(j => j["buffers"][0]["uri"] = "external.bin", "external buffer");
        Bad(j => j["images"][0]["uri"] = "external.png", "external image");
        Bad(j => j["extensions"]["VRMC_vrm"]["humanoid"]["humanBones"].AsObject().Remove("hips"), "missing hips");
        Bad(j => j["scenes"][0]["nodes"].AsArray().Add(j["scenes"][0]["nodes"][0].GetValue<int>()), "duplicate root");
        Bad(j => j["skins"][0]["joints"][0] = int.MaxValue, "bad joint");
        Bad(j => j["bufferViews"][0]["byteOffset"] = int.MaxValue, "buffer overflow");
        Bad(j => j["bufferViews"][0]["byteLength"] = 1, "accessor range");
        Bad(j => j["accessors"][0]["count"] = int.MaxValue, "accessor size");
    }
    Console.WriteLine($"PASS · {count} checks");
}
finally
{
    Directory.Delete(directory, true);
}
