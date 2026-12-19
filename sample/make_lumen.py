# SPDX-License-Identifier: AGPL-3.0-only
"""Build the original Lumen test robot with Python 3. No external assets."""
import json
import math
from pathlib import Path
import struct
import zlib

nodes, ids, origins, humanoid = [], {}, {}, {}
palette = {"shell": "fcb240", "suit": "284855", "seal": "112432",
           "lens": "0b1a24", "glow": "63fff1", "ceramic": "f6eee1", "red": "f25235"}
parts = {name: ([], [], [], [], []) for name in palette}


def joint(name, parent, x, y, z, human=True):
    ids[name] = len(nodes)
    if human:
        humanoid[name] = {"node": ids[name]}
    base = origins[parent] if parent else (0, 0, 0)
    origins[name] = x, y, z
    if parent:
        nodes[ids[parent]].setdefault("children", []).append(ids[name])
    nodes.append(dict(name=name, translation=[round(v - b, 6) for v, b in zip((x, y, z), base)]))


def pod(bone, color, x, y, z, a, b, c, exponent=.68, blink=False):
    # Superellipsoid in bind space. Use analytic normals for the curved panels.
    def power(v, k):
        return math.copysign(abs(v) ** k, v)
    pos, normal, skin, indices, delta = parts[color]
    start = len(pos)
    rings, sides = 10, 20
    for i in range(rings + 1):
        lat = math.pi * (i / rings - .5)
        for j in range(sides):
            lon = 2 * math.pi * j / sides
            unit = (math.cos(lat) * math.cos(lon), math.sin(lat), math.cos(lat) * math.sin(lon))
            p = tuple(r * power(t, exponent) for t, r in zip(unit, (a, b, c)))
            n = tuple(power(t, 2 - exponent) / r for t, r in zip(unit, (a, b, c)))
            pos.append((x + p[0], y + p[1], z + p[2]))
            normal.append(tuple(t / math.hypot(*n) for t in n))
            skin.append((ids[bone], 0, 0, 0))
            delta.append((0, -.9 * p[1] if blink else 0, 0))
            if i < rings:
                u = start + i * sides + j
                v = start + i * sides + (j + 1) % sides
                if i > 0:
                    indices.extend((u, u + sides, v))
                if i < rings - 1:
                    indices.extend((v, u + sides, v + sides))


joint("hips", None, 0, .92, 0)
joint("spine", "hips", 0, 1.08, 0)
joint("chest", "spine", 0, 1.25, 0)
joint("neck", "chest", 0, 1.46, 0)
joint("head", "neck", 0, 1.54, 0)
joint("aerial", "head", 0, 1.872, -.02, False)
joint("beacon", "aerial", 0, 2.02, -.02, False)

pod("hips", "seal", 0, .93, 0, .173, .126, .118)
pod("hips", "suit", 0, .981, 0, .193, .057, .142, .38)
pod("hips", "ceramic", 0, .985, .142, .06, .038, .014, .3)
pod("hips", "red", 0, .985, .158, .032, .021, .004, .3)
pod("spine", "suit", 0, 1.113, 0, .156, .15, .112)
pod("chest", "shell", 0, 1.298, 0, .225, .163, .142)
pod("chest", "seal", 0, 1.305, .138, .077, .077, .028, 1)
pod("chest", "glow", 0, 1.305, .162, .047, .047, .01, 1)
pod("chest", "suit", 0, 1.265, -.155, .163, .197, .079, .35)
pod("chest", "shell", 0, 1.28, -.224, .115, .143, .024, .35)
for y in (1.22, 1.27, 1.32):
    pod("chest", "seal", 0, y, -.249, .078, .011, .006, .5)
pod("neck", "red", 0, 1.473, 0, .175, .053, .161)
pod("head", "ceramic", 0, 1.69, 0, .228, .203, .198, .72)
pod("head", "seal", 0, 1.675, .12, .215, .148, .108, .73)
pod("head", "lens", 0, 1.675, .156, .201, .129, .087, .72)
pod("head", "shell", 0, 1.818, -.016, .237, .094, .214, .74)
pod("head", "shell", 0, 1.789, .095, .246, .024, .182, .65)
pod("head", "seal", 0, 1.921, -.02, .044, .025, .044)
pod("aerial", "seal", 0, 1.968, -.02, .011, .068, .011)
pod("beacon", "glow", 0, 2.023, -.02, .032, .032, .032, 1)

for side, s in (("left", 1), ("right", -1)):
    def limb(name, parent, x, y, z=0):
        joint(side + name, parent if parent in ("hips", "chest") else side + parent, x*s, y, z)
    def panel(name, color, x, y, z, a, b, c, k=.7):
        pod(side + name, color, x*s, y, z, a, b, c, k)
    pod("head", "glow", s*.082, 1.68, .239, .027, .054, .009, .9, True)
    pod("head", "suit", s*.224, 1.682, -.02, .041, .095, .095)
    pod("head", "shell", s*.255, 1.682, -.02, .024, .068, .068)
    limb("Shoulder", "chest", .105, 1.385)
    limb("UpperArm", "Shoulder", .22, 1.385)
    limb("LowerArm", "UpperArm", .526, 1.385)
    limb("Hand", "LowerArm", .8, 1.385)
    limb("UpperLeg", "hips", .107, .884)
    limb("LowerLeg", "UpperLeg", .107, .501, .012)
    limb("Foot", "LowerLeg", .107, .109)
    limb("Toes", "Foot", .107, .054, .134)
    panel("UpperArm", "ceramic", .237, 1.385, 0, .108, .104, .115)
    panel("UpperArm", "suit", .388, 1.385, 0, .137, .071, .071)
    panel("UpperArm", "shell", .396, 1.385, 0, .047, .074, .074)
    panel("LowerArm", "seal", .526, 1.385, 0, .078, .078, .078, 1)
    panel("LowerArm", "shell", .668, 1.385, 0, .13, .087, .087)
    panel("LowerArm", "ceramic", .755, 1.385, 0, .028, .085, .085)
    panel("Hand", "seal", .847, 1.385, 0, .092, .053, .067)
    panel("Hand", "suit", .834, 1.362, .056, .05, .042, .032)
    panel("UpperLeg", "suit", .107, .715, 0, .096, .192, .103)
    panel("UpperLeg", "shell", .107, .732, 0, .098, .033, .105)
    panel("LowerLeg", "seal", .107, .501, .011, .091, .093, .093, 1)
    panel("LowerLeg", "ceramic", .107, .49, .084, .081, .081, .05)
    panel("LowerLeg", "shell", .107, .31, .001, .093, .169, .105)
    panel("LowerLeg", "suit", .107, .17, 0, .1, .058, .111)
    panel("Foot", "seal", .107, .07, .043, .102, .069, .167, .48)
    panel("Foot", "ceramic", .107, .092, .098, .104, .046, .128, .58)

blob, views, accessors = bytearray(), [], []


def view(data):
    blob.extend(bytes(-len(blob) % 4))
    views.append(dict(buffer=0, byteOffset=len(blob), byteLength=len(data)))
    blob.extend(data)
    return len(views) - 1


def channel(items, kind, fmt="f", bounds=False):
    data = b"".join(struct.pack("<" + fmt * len(row), *row) for row in items)
    a = dict(bufferView=view(data), type=kind, count=len(items),
             componentType={"f": 5126, "B": 5121, "H": 5123}[fmt])
    if bounds:
        a.update(min=list(map(min, zip(*items))), max=list(map(max, zip(*items))))
    accessors.append(a)
    return len(accessors) - 1


materials, primitives = [], []
for name, (pos, normal, skin, indices, delta) in parts.items():
    rgb = [((v / 255 + .055) / 1.055) ** 2.4 for v in bytes.fromhex(palette[name])]
    materials.append(dict(name=name, pbrMetallicRoughness=dict(baseColorFactor=rgb + [1], metallicFactor=0, roughnessFactor=.8)))
    attributes = dict(POSITION=channel(pos, "VEC3", bounds=True), NORMAL=channel(normal, "VEC3"),
                      JOINTS_0=channel(skin, "VEC4", "B"), WEIGHTS_0=channel([(1, 0, 0, 0)] * len(pos), "VEC4"))
    primitives.append(dict(attributes=attributes, indices=channel([(i,) for i in indices], "SCALAR", "H"),
                           material=len(materials) - 1, targets=[dict(POSITION=channel(delta, "VEC3", bounds=True))]))

binds = [(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, -x, -y, -z, 1) for x, y, z in origins.values()]
skin = dict(joints=list(range(len(nodes))), inverseBindMatrices=channel(binds, "MAT4"), skeleton=0)
body = len(nodes)
nodes.append(dict(name="Lumen", skin=0, mesh=0))


def icon():
    def chunk(name, data):
        return struct.pack(">I", len(data)) + name + data + struct.pack(">I", zlib.crc32(name + data))
    def pixel(x, y):
        if (abs(x) - 27)**2 / 8**2 + (y - 142)**2 / 17**2 < 1:
            return "glow"
        if (x / 78)**4 + ((y - 144) / 46)**4 < 1 and y > 108:
            return "lens"
        if x*x + (y - 34)**2 < 95:
            return "glow"
        if abs(x) < 3 and 34 < y < 73:
            return "ceramic"
        if (x / 92)**4 + ((y - 108) / 9)**4 < 1 or (x / 79)**2 + ((y - 104) / 45)**2 < 1 and y < 108:
            return "shell"
        if (x / 84)**2 + ((y - 138) / 76)**2 < 1:
            return "ceramic"
        if (x / 60)**2 + ((y - 208) / 15)**2 < 1:
            return "red"
        return "suit"
    scan = b"".join(b"\0" + b"".join(bytes.fromhex(palette[pixel(x, y)]) for x in range(-128, 128)) for y in range(256))
    header = struct.pack(">IIBBBBB", 256, 256, 8, 2, 0, 0, 0)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(scan)) + chunk(b"IEND", b"")


portrait = dict(bufferView=view(icon()), mimeType="image/png")
vrm = dict(specVersion="1.0", meta=dict(name="Lumen", version="1.0", authors=["DEVOUR VRM Avatar Mod"],
           licenseUrl="https://vrm.dev/licenses/1.0/", avatarPermission="everyone", allowRedistribution=True,
           modification="allowModificationRedistribution", thumbnailImage=0),
           humanoid=dict(humanBones=humanoid), expressions=dict(preset=dict(blink=dict(
               morphTargetBinds=[dict(node=body, index=0, weight=1)]))))
spring = dict(specVersion="1.0", springs=[dict(name="Aerial", joints=[
    dict(node=ids["aerial"], stiffness=2, dragForce=.53), dict(node=ids["beacon"])])])
doc = dict(asset=dict(version="2.0", generator="Lumen"), extensionsUsed=["VRMC_vrm", "VRMC_springBone"],
           extensions=dict(VRMC_vrm=vrm, VRMC_springBone=spring), scene=0, scenes=[dict(nodes=[0, body])],
           nodes=nodes, meshes=[dict(primitives=primitives, weights=[0])], skins=[skin], materials=materials,
           images=[portrait], buffers=[dict(byteLength=len(blob))], bufferViews=views, accessors=accessors)
data = json.dumps(doc, separators=(",", ":")).encode()
data += b" " * (-len(data) % 4)
blob.extend(bytes(-len(blob) % 4))
glb = struct.pack("<4sIII4s", b"glTF", 2, 28 + len(data) + len(blob), len(data), b"JSON")
Path(__file__).with_name("Lumen.vrm").write_bytes(glb + data + struct.pack("<I4s", len(blob), b"BIN\0") + blob)

