#!/usr/bin/env python3
"""Turns a bear made for the WildMesh skeleton (a .glb file from Sketchfab) into the files of the mod.
  import_bear.py moves <model.glb> <output folder>          writes bear-moves.bin: skeleton and movements
  import_bear.py look <model.glb> <output folder> <name>    writes <name>.bin, <name>-colour.jpg, <name>-bumps.jpg
Where the models come from and what their makers allow: THIRD-PARTY-NOTICES.md. Needs: numpy scipy pillow."""
import gzip, io, json, struct, sys
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter
from scipy.spatial.transform import Rotation as R, Slerp

what, source, out = sys.argv[1:4]
raw = open(source, "rb").read()
size = struct.unpack("<I", raw[12:16])[0]
gltf, binary = json.loads(raw[20:20 + size]), raw[28 + size:]
nodes = gltf["nodes"]
parent = {c: i for i, n in enumerate(nodes) for c in n.get("children", [])}
joints = gltf["skins"][0]["joints"]
RATE = 30
FROM_CM = .01


def read(i):
    a = gltf["accessors"][i]
    v = gltf["bufferViews"][a["bufferView"]]
    kind = {5126: "<f4", 5123: "<u2", 5125: "<u4", 5121: "u1"}[a["componentType"]]
    many = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}[a["type"]]
    wide = np.dtype(kind).itemsize * many
    step = v.get("byteStride", wide)
    start = v.get("byteOffset", 0) + a.get("byteOffset", 0)
    rows = np.frombuffer(binary, np.uint8, (a["count"] - 1) * step + wide, start)
    rows = np.lib.stride_tricks.as_strided(rows, (a["count"], wide), (step, 1)).copy()
    return np.frombuffer(rows.tobytes(), kind).reshape(a["count"], many)


def short(node):
    """RigLBLeg1_03 -> LBLeg1"""
    return nodes[node]["name"].removeprefix("Rig").removeprefix("Rig").rsplit("_", 1)[0]


# The bones from the pelvis on, parents first. What stands above it only moves the bear through the world: that is the game's part.
bones = [j for j in joints if short(j) not in ("_rootJoint", "", "Root", "_root")]
assert short(bones[0]) == "Pelvis"
root = parent[bones[0]]
place_of = {b: i for i, b in enumerate(bones)}
rest = {j: (np.array(nodes[j].get("translation", (0, 0, 0)), float), R.from_quat(nodes[j].get("rotation", (0, 0, 0, 1)))) for j in [root, *bones]}
holder = nodes[parent[parent[parent[root]]]] if "scale" not in nodes[parent[parent[root]]] else nodes[parent[parent[root]]]
stretch = np.array(holder.get("scale", (1, 1, 1)))  # Across, up, along.
FLIP = np.diag([-1., 1, 1])  # The game's x points the other way.


def matrix(t, r):
    m = np.eye(4)
    m[:3, :3], m[:3, 3] = r.as_matrix(), t
    return m


def flipped(r):
    """The same turn, seen in the mirror."""
    q = np.atleast_2d(r.as_quat())
    return q * [1, -1, -1, 1]


def write(name, data):
    with open(f"{out}/{name}", "wb") as file:
        file.write(gzip.compress(bytes(data), 9, mtime=0))
    print(name, len(data), "bytes unpacked")


# Name in the mod, name in the file, does it go on for ever, is it a way of walking (the bear stays in its place, the game moves it).
CLIPS = [
    ("Stand", "Stand_Breathing_01", 1, 0), ("Idle1", "Stand_Idle_01", 0, 0), ("Idle2", "Stand_Idle_02", 0, 0), ("Eat", "Stand_Eating_01", 1, 0),
    ("Angry", "StandAngry_Breathing_01", 1, 0), ("AngryIdle", "StandAngry_Breathing_02", 0, 0),
    ("Slow", "WalkSlow", 1, 1), ("SlowL", "WalkSlowL", 1, 1), ("SlowR", "WalkSlowR", 1, 1), ("Walk", "Walk", 1, 1), ("WalkL", "WalkL", 1, 1), ("WalkR", "WalkR", 1, 1),
    ("Trot", "Trot", 1, 1), ("TrotL", "TrotL", 1, 1), ("TrotR", "TrotR", 1, 1), ("Run", "Run", 1, 1), ("RunL", "Loco_RunL", 1, 1), ("RunR", "RunR", 1, 1),
    ("Sprint", "Sprint", 1, 1), ("SprintL", "SprintL", 1, 1), ("SprintR", "SprintR", 1, 1), ("TurnL", "Trans_TurnL", 1, 1), ("TurnR", "Trans_TurnR", 1, 1),
    ("Rise", "Trans_Stand_to_StandHind", 0, 0), ("Tall", "StandHind_Idle_02", 1, 0), ("Down", "Trans_StandHind_to_Stand", 0, 0),
    ("Slam", "Attack_StandAngry_01_High", 0, 0), ("Swipe", "Attack_StandAngry_01_Low", 0, 0), ("Leap", "Attack_Run_01_AttackF", 0, 1),
    ("Hit", "Hit_Stand_F01", 0, 0), ("Die", "Death_Stand_R01", 0, 0),
    ("LieDown", "Trans_Stand_to_Lying", 0, 0), ("Lie", "Lying_Breathing_01", 1, 0), ("LieIdle", "Lying_Idle_02", 1, 0), ("GetUp", "Trans_Lying_to_Stand", 0, 0),
]


def moves():
    by_name = {a["name"]: a for a in gltf["animations"]}
    data = bytearray(struct.pack("<4sHHH", b"BMOV", 1, len(bones), len(CLIPS)))
    for b in bones:
        name = short(b).encode()
        t = FLIP @ rest[b][0] * FROM_CM
        data += struct.pack("<B", len(name)) + name + struct.pack("<h3f", place_of.get(parent[b], -1), *t)
    ends = {}
    for name, theirs, loops, walks in CLIPS:
        clip = by_name[theirs]
        tracks = {}
        for c in clip["channels"]:
            s = clip["samplers"][c["sampler"]]
            tracks[c["target"]["node"], c["target"]["path"]] = read(s["input"])[:, 0].astype(float), read(s["output"]).astype(float)
        long = max(t[-1] for t, _ in tracks.values())
        count = max(2, round(long * RATE) + 1)
        times = np.linspace(0, long, count)

        def turn(b):
            if (b, "rotation") not in tracks:
                return R.from_quat(np.repeat(rest[b][1].as_quat()[None], count, 0))
            t, v = tracks[b, "rotation"]
            return R.from_quat(np.repeat(v, count, 0)) if len(t) == 1 else Slerp(t, R.from_quat(v))(np.clip(times, t[0], t[-1]))

        def place(b):
            if (b, "translation") not in tracks:
                return np.repeat(rest[b][0][None], count, 0)
            t, v = tracks[b, "translation"]
            return np.stack([np.interp(times, t, v[:, k]) for k in range(3)], -1)

        for b in bones[1:]:
            off = np.abs(place(b) - rest[b][0]).max()
            if off > .6:
                print(f"  {name}: {short(b)} moves {off:.1f} cm away from its joint, left out")
        rt, rr = place(root), turn(root)
        # How it goes on: metres a second, and the turn.
        ahead = np.linalg.norm(np.diff(rt * [1, 0, stretch[2] / stretch[0]], axis=0), axis=1).sum() * FROM_CM * stretch[0] / long
        turns = np.unwrap((rr * rr[0].inv()).as_euler("YXZ")[:, 0])[-1] / long
        if walks:
            rt, rr = np.repeat(rt[:1] * [0, 1, 0], count, 0), R.from_quat(np.repeat(rr[0].as_quat()[None], count, 0))
        elif name in ("Lie", "LieIdle", "GetUp", "Tall", "Down"):
            # Goes on where the movement before it ended.
            rt = rt - rt[0] + ends[{"Lie": "LieDown", "LieIdle": "LieDown", "GetUp": "LieDown", "Tall": "Rise", "Down": "Rise"}[name]]
        ends[name] = rt[-1]
        hips = (rt + rr.apply(place(bones[0]))) @ FLIP * FROM_CM
        q = np.stack([flipped(rr * turn(bones[0])), *(flipped(turn(b)) for b in bones[1:])], 1)
        data += struct.pack("<B", len(name)) + name.encode() + struct.pack("<HfffB", count, long, ahead, -turns, loops)
        data += hips.astype("<f4").tobytes() + np.round(q * 32767).astype("<i2").tobytes()
        print(f"  {name:10} {long:5.2f} s {ahead:5.2f} m/s {np.degrees(-turns):6.1f} deg/s  hips {np.round(hips[0], 2)} to {np.round(hips[-1], 2)}, repeats within {np.degrees((R.from_quat(q[0]) * R.from_quat(q[-1]).inv()).magnitude().max()):.1f} deg")
    write("bear-moves.bin", data)


def pixels(texture):
    v = gltf["bufferViews"][gltf["images"][gltf["textures"][texture["index"]]["source"]]["bufferView"]]
    return Image.open(io.BytesIO(binary[v.get("byteOffset", 0):][:v["byteLength"]])).convert("RGB")


def look(name):
    inverse = read(gltf["skins"][0]["inverseBindMatrices"]).reshape(-1, 4, 4).transpose(0, 2, 1).astype(float)
    globe = {root: matrix(*rest[root])}
    for b in bones:
        globe[b] = globe[parent[b]] @ matrix(*rest[b])
    # From the points of the file to the standing bear.
    base = globe[bones[0]] @ inverse[joints.index(bones[0])]
    mirror = np.diag([-FROM_CM, FROM_CM, FROM_CM, 1.])
    back = np.linalg.inv(mirror @ base)
    # Bone space keeps metres, too.
    binds = [mirror @ inverse[joints.index(b)] @ back for b in bones]
    to_bone = np.array([place_of.get(j, 0) for j in joints])

    P, N, UV, W, B, F, tiles = [], [], [], [], [], [], []
    many = 0
    meshes = [m["primitives"][0] for m in gltf["meshes"]]
    for q in meshes:
        a = q["attributes"]
        p = read(a["POSITION"]).astype(float)
        P.append((np.c_[p, np.ones(len(p))] @ (mirror @ base).T)[:, :3])
        n = read(a["NORMAL"]) @ np.linalg.inv((mirror @ base)[:3, :3])
        N.append(n / np.linalg.norm(n, axis=1, keepdims=True))
        UV.append(read(a["TEXCOORD_0"]).astype(float))
        w = read(a["WEIGHTS_0"]).astype(float)
        W.append(w / w.sum(1, keepdims=True))
        B.append(to_bone[read(a["JOINTS_0"])])
        F.append(read(q["indices"]).reshape(-1, 3).astype(int)[:, ::-1] + many)  # The mirror turns every triangle round.
        many += len(p)
        m = gltf["materials"][q["material"]]
        plain = m.get("extensions", {}).get("KHR_materials_pbrSpecularGlossiness", {}).get("diffuseTexture") or m["pbrMetallicRoughness"]["baseColorTexture"]
        tiles.append((pixels(plain), pixels(m["normalTexture"]) if "normalTexture" in m else None))

    # All pictures in one, side by side: the largest ones first, small ones in a strip below.
    TILE, LOW = 1024, 256
    big = [i for i, t in enumerate(tiles) if t[0].width >= 512]
    small = [i for i in range(len(tiles)) if i not in big]
    wide, high = TILE * len(big), TILE + (LOW if small else 0)
    colour, bumps = Image.new("RGB", (wide, high)), Image.new("RGB", (wide, high), (128, 128, 255))
    for row, size in ((big, TILE), (small, LOW)):
        for k, i in enumerate(row):
            at = k * size, 0 if size == TILE else TILE
            picture = tiles[i][0].resize((size, size), Image.LANCZOS)
            colour.paste(picture, at)
            # The maker's relief is coarse. The single strands come from the picture itself: light hair lies on top.
            grey = np.asarray(picture, float).mean(2) / 255
            strands = gaussian_filter(grey, .6) - gaussian_filter(grey, 6)
            dy, dx = np.gradient(strands)
            slope = np.zeros((size, size, 2))
            if tiles[i][1]:
                n = np.asarray(tiles[i][1].resize((size, size), Image.BICUBIC), float) / 127.5 - 1
                slope = n[..., :2] / np.maximum(n[..., 2:], .2)
            if size == TILE:
                slope = slope + np.stack([-dx, dy], -1) * 4
            n = np.dstack([slope, np.ones((size, size))])
            n /= np.linalg.norm(n, axis=2, keepdims=True)
            bumps.paste(Image.fromarray(np.round((n * .5 + .5) * 255).astype(np.uint8)), at)
            u, v = UV[i][:, 0], UV[i][:, 1]
            UV[i] = np.stack([(at[0] + u * size) / wide, 1 - (at[1] + v * size) / high], -1)  # The game counts from below.
    colour.save(f"{out}/{name}-colour.jpg", quality=90)
    bumps.save(f"{out}/{name}-bumps.jpg", quality=88)

    P, N, UV, W, B, F = map(np.concatenate, (P, N, UV, W, B, F))
    w8 = np.round(W * 255).astype(int)
    w8[np.arange(len(w8)), w8.argmax(1)] += 255 - w8.sum(1)
    data = bytearray(struct.pack("<4sHHII3f", b"BEAR", 3, len(bones), len(P), F.size, *stretch))
    for b, m in zip(bones, binds):
        data += struct.pack("<B", len(short(b))) + short(b).encode() + m[:3].astype("<f4").tobytes()
    data += P.astype("<f4").tobytes() + np.round(N * 127).astype(np.int8).tobytes() + np.round(UV * 65535).astype("<u2").tobytes()
    data += B.astype(np.uint8).tobytes() + w8.astype(np.uint8).tobytes() + F.astype("<u4").tobytes()
    turned = np.einsum("ij,ij->i", np.cross(P[F[:, 1]] - P[F[:, 0]], P[F[:, 2]] - P[F[:, 0]]), N[F].mean(1))
    print(f"{len(P)} points, {len(F)} triangles ({(turned > 0).mean():.0%} face outward for the game), size {np.round((P.max(0) - P.min(0)) * stretch, 2)} m, lowest {P[:, 1].min():.3f}, stretch {np.round(stretch, 2)}")
    write(f"{name}.bin", data)


moves() if what == "moves" else look(sys.argv[4])
