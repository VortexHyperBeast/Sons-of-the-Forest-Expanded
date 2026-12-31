#!/usr/bin/env python3
"""Makes mods/ExpandedCore/Ak/ from the two downloads of "FPS AK-74m animations" (see tools/ak/README.md for what is in them).
python3 -I tools/ak/make.py <folder of the glTF zip> <folder of the original zip> <mods/ExpandedCore/Ak>
Needs numpy, scipy and pillow. The result is in Unity's directions (x to the right, y up, z along the barrel) and in metres."""
import json, struct, sys, wave
from pathlib import Path
import numpy as np
from PIL import Image
from scipy.spatial.transform import Rotation as R

GLTF, ORIG, OUT = map(Path, sys.argv[1:4])
g = json.load(open(GLTF / 'scene.gltf')); B = open(GLTF / 'scene.bin', 'rb').read(); N = g['nodes']
PARENT = {c: i for i, n in enumerate(N) for c in n.get('children', [])}
SCALE = 0.687  # Units of the model to metres: with it the rifle is 0.94 m long, as a real one.
FPS = 60
FLIP = np.array([-1.0, 1.0, 1.0])
PARTS = [85, 86, 88, 90, 92]  # body, bolt, trigger, safety, magazine
SPARE = 94  # the second magazine
HANDS = [(30, [(51, 52, 53, 54), (32, 33, 34, 35), (37, 38, 39, 40), (42, 43, 44, 45), (47, 48, 49, 50)]),
         (58, [(79, 80, 81, 82), (60, 61, 62, 63), (65, 66, 67, 68), (70, 71, 72, 73), (75, 76, 77, 78)])]
CLIPS = [('hold', 'Rig|AK_Idle'), ('shot', 'Rig|AK_Shot'), ('reload', 'Rig|AK_Reload'), ('reload2', 'Rig|AK_Reload_var2'), ('reloadEmpty', 'Rig|AK_Reload_full')]


def read(i):
    a = g['accessors'][i]; v = g['bufferViews'][a['bufferView']]
    kind = {5126: '<f4', 5123: '<u2', 5125: '<u4', 5121: 'u1'}[a['componentType']]; many = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4, 'MAT4': 16}[a['type']]
    size = np.dtype(kind).itemsize * many; step = v.get('byteStride', size); at = v.get('byteOffset', 0) + a.get('byteOffset', 0)
    raw = np.frombuffer(B, np.uint8, (a['count'] - 1) * step + size, at)
    return np.frombuffer(np.lib.stride_tricks.as_strided(raw, (a['count'], size), (step, 1)).copy().tobytes(), kind).reshape(a['count'], many)


J = g['skins'][0]['joints']; BIND = read(g['skins'][0]['inverseBindMatrices']).reshape(-1, 4, 4).transpose(0, 2, 1)
bind = lambda i: BIND[J.index(i)]


def world(i, pose, known):
    if i in known:
        return known[i]
    n = N[i]
    if 'matrix' in n:
        m = np.array(n['matrix']).reshape(4, 4).T
    else:
        p = pose.get(i, {}); m = np.eye(4)
        m[:3, :3] = R.from_quat(p.get('rotation', n.get('rotation', (0, 0, 0, 1)))).as_matrix() * np.array(p.get('scale', n.get('scale', (1, 1, 1))))
        m[:3, 3] = p.get('translation', n.get('translation', (0, 0, 0)))
    if i in PARENT:
        m = world(PARENT[i], pose, known) @ m
    known[i] = m
    return m


class Clip:
    def __init__(self, name):
        a = next(a for a in g['animations'] if a['name'] == name)
        self.tracks = [(c['target']['node'], c['target']['path'], read(a['samplers'][c['sampler']]['input'])[:, 0], read(a['samplers'][c['sampler']]['output'])) for c in a['channels']]
        self.length = float(max(t[-1] for _, _, t, _ in self.tracks))

    def at(self, time):
        pose = {}
        for node, path, t, v in self.tracks:
            if len(t) == 1:
                value = v[0]
            else:
                j = int(np.clip(np.searchsorted(t, time) - 1, 0, len(t) - 2)); f = np.clip((time - t[j]) / (t[j + 1] - t[j]), 0, 1); b = v[j + 1]
                value = v[j] * (1 - f) + (-b if path == 'rotation' and v[j] @ b < 0 else b) * f
                if path == 'rotation':
                    value = value / np.linalg.norm(value)
            pose.setdefault(node, {})[path] = value
        return pose


unit = lambda v: v / np.linalg.norm(v)
rigid = lambda m: m[:3, :3] / np.linalg.norm(m[:3, 0])  # The model has one scale in all directions.
MIRROR = np.diag(FLIP)


def turn(m):
    """A rotation as Unity's quaternion, always with w >= 0 being decided by whoever blends."""
    return R.from_matrix(MIRROR @ m @ MIRROR).as_quat()


def look(forward, up):
    """Unity's Quaternion.LookRotation, for points that are already in Unity's directions."""
    z = unit(forward); x = unit(np.cross(up, z))
    return np.stack([x, np.cross(z, x), z], 1)


first = {}
START = world(85, Clip('Rig|AK_Idle').at(0), first) @ bind(85); START_TURN = rigid(START)
WORLD_SCALE = np.linalg.norm(START[:3, 0])


def frame(pose):
    known = {}; gun = world(85, pose, known) @ bind(85); back = np.linalg.inv(gun)
    # How the rifle moved since the first frame of holding it, seen from the rifle itself.
    moved = START_TURN.T @ (gun[:3, 3] - START[:3, 3]) / WORLD_SCALE * SCALE
    row = [*(moved * FLIP / 2), *turn(START_TURN.T @ rigid(gun))]
    for part in PARTS[1:] + [SPARE]:
        m = back @ world(part, pose, known) @ bind(part)
        row += [*(m[:3, 3] * SCALE * FLIP / 2), *turn(rigid(m))]
    for wrist, fingers in HANDS:
        at = lambda i: (back @ world(i, pose, known))[:3, 3] * SCALE * FLIP
        w, thumb, index, middle, little = at(wrist), fingers[0], fingers[1], fingers[2], fingers[4]
        hand = look(at(middle[0]) - w, at(index[0]) - at(little[0]))
        row += [*(at(middle[0]) / 2), *R.from_matrix(hand).as_quat()]
        for finger in fingers:
            for a, b in zip(finger, finger[1:]):
                row += [*(hand.T @ unit(at(b) - at(a)))]
    return np.array(row)


def mesh(out, points, normals, tangents, uv, faces):
    used = np.unique(faces); new = np.full(len(points), -1); new[used] = np.arange(len(used)); faces = new[faces].reshape(-1, 3)[:, ::-1]
    points, normals, tangents, uv = points[used] * SCALE * FLIP, normals[used] * FLIP, tangents[used] * [-1, 1, 1, -1], uv[used]
    out.write(struct.pack('<ii', len(used), faces.size))
    out.write(np.round(points * 32767).astype('<i2').tobytes())
    out.write(np.round(np.clip(normals, -1, 1) * 127).astype('i1').tobytes())
    out.write(np.round(np.clip(tangents, -1, 1) * 127).astype('i1').tobytes())
    out.write(np.round(np.stack([uv[:, 0], 1 - uv[:, 1]], 1).clip(0, 1) * 65535).astype('<u2').tobytes())
    out.write(faces.astype('<u2').tobytes())
    print('  mesh', len(used), 'points', faces.size // 3, 'triangles')


OUT.mkdir(parents=True, exist_ok=True)
with open(OUT / 'ak.bin', 'wb') as out:
    out.write(b'AK74'); out.write(struct.pack('<i', len(PARTS)))
    p = g['meshes'][1]['primitives'][0]; a = p['attributes']
    data = [read(a[k]).astype(float) for k in ('POSITION', 'NORMAL', 'TANGENT', 'TEXCOORD_0')]; bone = read(a['JOINTS_0'])[:, 0]; faces = read(p['indices'])[:, 0].astype(int).reshape(-1, 3)
    for part in PARTS:
        mesh(out, *data, faces[bone[faces[:, 0]] == J.index(part)].ravel())
    out.write(struct.pack('<ii', len(CLIPS), len(frame({}))))
    for name, source in CLIPS:
        clip = Clip(source); count = 1 if name == 'hold' else int(round(clip.length * FPS)) + 1
        rows = np.stack([frame(clip.at(min(i / FPS, clip.length))) for i in range(count)])
        assert abs(rows).max() <= 1.0001, name
        out.write(struct.pack('<16sif', name.encode(), count, count / FPS if count == 1 else clip.length)); out.write(np.round(rows.clip(-1, 1) * 32767).astype('<i2').tobytes())
        print('  clip', name, count, 'frames', round(clip.length, 3), 's')

pick = lambda name, size: Image.open(ORIG / 'textures' / name).resize((size, size), Image.LANCZOS)
pick('ak74m_AlbedoTransparency.png', 2048).convert('RGB').save(OUT / 'ak-colour.jpg', quality=88)
pick('ak74m_Normal.png', 2048).convert('RGB').save(OUT / 'ak-bumps.jpg', quality=90)
# Unity's mask: red metal, green light in corners, blue unused, alpha how smooth.
metal, corners, rough = (pick(f'ak74m_{n}.png', 1024).convert('L') for n in ('Metallic', 'AO', 'Roughness'))
Image.merge('RGBA', (metal, corners, Image.new('L', metal.size), rough.point(lambda v: 255 - v))).save(OUT / 'ak-mask.png', optimize=True)

# The game has no sounds for a magazine, so these three are made up here: short bursts of noise and a few ringing tones of steel.
RATE = 44100; rng = np.random.default_rng(74)


def click(length, tones, noise, fade, low=0.25):
    t = np.arange(int(length * RATE)) / RATE; hiss = rng.normal(size=len(t)); soft = np.convolve(hiss, np.ones(9) / 9, 'same')
    sound = (hiss * (1 - low) + soft * 3 * low) * np.exp(-t / noise) * 0.5
    for hz, loud in tones:
        sound = sound + loud * np.sin(2 * np.pi * hz * t + rng.uniform(0, 6)) * np.exp(-t / fade * (0.7 + hz / 4000))
    return sound * np.minimum(1, t / 0.0008)


def scrape(length, loud):
    t = np.arange(int(length * RATE)) / RATE; n = np.convolve(rng.normal(size=len(t)), np.ones(5) / 5, 'same')
    return n * loud * np.sin(np.pi * t / length) ** 1.5


def sound(name, length, pieces):
    whole = np.zeros(int(length * RATE))
    for at, piece in pieces:
        i = int(at * RATE); piece = piece[:len(whole) - i]; whole[i:i + len(piece)] += piece
    whole = whole / abs(whole).max() * 0.8 * np.minimum(1, (len(whole) - np.arange(len(whole))) / 400)
    with wave.open(str(OUT / name), 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE); w.writeframes((whole * 32767).astype('<i2').tobytes())


steel = [(1150, .22), (1890, .2), (2740, .16), (4120, .1), (5630, .06)]; dull = [(420, .3), (760, .22), (1330, .12)]
sound('ak-out.wav', 0.42, [(0, click(.12, steel, .006, .02)), (.05, scrape(.16, .25)), (.17, click(.2, dull, .012, .035, .6))])
sound('ak-in.wav', 0.40, [(0, click(.15, dull, .010, .03, .6)), (.06, scrape(.12, .22)), (.17, click(.2, steel + dull, .009, .03, .4))])
sound('ak-bolt.wav', 0.46, [(0, click(.1, steel, .006, .02)), (.02, scrape(.13, .4)), (.13, click(.1, steel + dull, .010, .025, .4)), (.23, scrape(.06, .4)), (.28, click(.17, steel + dull, .012, .04, .45))])
sound('ak-dry.wav', 0.12, [(0, click(.12, [(2300, .3), (3700, .2)], .004, .012))])
