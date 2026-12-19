// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Runtime.InteropServices;

namespace Devour.VRMAvatarMod.Models
{
    // Only the game adapter needs these slots. Other VRM nodes remain in the hierarchy.
    public enum BoneSlot : byte
    {
        None, Hips, Spine, Chest, Neck, Head,
        LeftShoulder, LeftArm, LeftForeArm, LeftHand,
        RightShoulder, RightArm, RightForeArm, RightHand,
        LeftUpLeg, LeftLeg, LeftFoot, LeftToes,
        RightUpLeg, RightLeg, RightFoot, RightToes, UpperChest,
        LeftHandThumb1, LeftHandThumb2, LeftHandThumb3,
        LeftHandIndex1, LeftHandIndex2, LeftHandIndex3,
        LeftHandMiddle1, LeftHandMiddle2, LeftHandMiddle3,
        LeftHandRing1, LeftHandRing2, LeftHandRing3,
        LeftHandPinky1, LeftHandPinky2, LeftHandPinky3,
        RightHandThumb1, RightHandThumb2, RightHandThumb3,
        RightHandIndex1, RightHandIndex2, RightHandIndex3,
        RightHandMiddle1, RightHandMiddle2, RightHandMiddle3,
        RightHandRing1, RightHandRing2, RightHandRing3,
        RightHandPinky1, RightHandPinky2, RightHandPinky3,
    }

    public enum SurfaceMode : byte { Opaque, Cutout, Transparent }

    public sealed class Details
    {
        public string Id = "", Name = "", Author = "", Version = "", Description = "";
        public int Triangles, Draws;
        public Map Portrait;
    }

    public sealed class Part
    {
        public int Parent;
        public BoneSlot BoneSlot;
        // local position, quaternion (xyzw), signed scale
        public float[] Pose;
    }

    public sealed class Map
    {
        public int Width, Height;
        public byte[] Encoded;
    }

    public sealed class Finish
    {
        public bool SampleDepthCoverage => Mode == SurfaceMode.Transparent && TransparentWithZWrite && RenderQueueOffset == 0 &&
            Texture >= 0 && Color[3] >= .99f;

        public static int DepthQueue(bool enabled, int original) =>
            enabled && original == 2501 ? 2500 : original;

        // Keep genuinely translucent overlays blended. Inspect a bounded grid at import only.
        public static bool MostlyOpaque(int width, int height, Func<int, int, float> alpha)
        {
            int columns = Math.Min(width, 16), rows = Math.Min(height, 16);
            if (columns <= 0 || rows <= 0) return false;
            int solid = 0;
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < columns; x++)
                    if (alpha((2*x+1)*width/(2*columns), (2*y+1)*height/(2*rows)) >= .99f) solid++;
            return solid * 10 >= columns * rows * 9;
        }

        public int Texture;
        public SurfaceMode Mode;
        public bool DoubleSided;
        public bool TransparentWithZWrite;
        public int RenderQueueOffset;
        public float Cutoff;
        public float[] Color, TilingOffset;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Influence
    {
        // Unity BoneWeight1 memory order.
        public float Weight;
        public int Index;
    }

    public sealed class Section
    {
        public int Material;
        public int[] Triangles;
    }

    public sealed class Group
    {
        public int Node;
        public int[] Bones;
        public float[] InverseBind;
        public float[] Vertices, Normals, UV;
        public byte[] Counts;
        public Influence[] Weights;
        public Section[] Sections;
        internal FaceShape[] Shapes = Array.Empty<FaceShape>();
    }

    public sealed class Model
    {
        public Details Info = new Details();
        public Part[] Nodes;
        internal SpringRig Springs;
        public Map[] Maps;
        public Finish[] Materials;
        public Group[] Groups;
    }
}
