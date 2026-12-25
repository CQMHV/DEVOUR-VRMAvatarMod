// SPDX-License-Identifier: AGPL-3.0-only
namespace Devour.VRMAvatarMod.Models;

internal enum Preset { Blink, Left, Right, Surprised, Aa, Ih, Ou, Ee, Oh }
internal readonly record struct FaceShape(Preset Key, float Weight, bool Binary, float[] Positions, float[] Normals);
