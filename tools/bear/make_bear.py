#!/usr/bin/env python3
"""Makes our own brown bear from nothing but the shapes below: mesh, bone weights, colour and bump picture.
Its bones are its own; Logic/BearMotion.cs moves them.
  make_bear.py <output folder>     writes bear.bin, bear-colour.jpg, bear-bumps.jpg
Needs: numpy scipy scikit-image xatlas fast-simplification pillow. Always makes the same bear."""
import gzip, struct, sys
import numpy as np
from scipy.ndimage import gaussian_filter, distance_transform_edt, map_coordinates
from scipy.spatial import cKDTree
from skimage import measure
from PIL import Image
import fast_simplification, xatlas

out = sys.argv[1]
rng = np.random.default_rng(7)
SIZE, STRIP = 1024, 64  # Pixels of the pictures, of the strip with the colours of single tufts.

# ---- bones: where the joints of a standing bear are (the names and their order are those of BearMotion.cs) ----
JOINTS = {
    "hips": (0, 1.30, -.60), "loin": (0, 1.34, -.30), "back": (0, 1.35, .0), "chest": (0, 1.34, .30),
    "neck": (0, 1.42, .66), "nape": (0, 1.49, .92), "head": (0, 1.545, 1.12), "jaw": (0, 1.45, 1.235),
}
TOES = {}
for side, s in (("L", -1), ("R", 1)):
    JOINTS |= {f"{side}_blade": (s * .15, 1.56, .44), f"{side}_arm": (s * .22, 1.09, .67), f"{side}_forearm": (s * .235, .76, .46), f"{side}_paw": (s * .195, .205, .56)}
    TOES[f"{side} fore"] = (s * .185, 0, .74)
for side, s in (("L", -1), ("R", 1)):
    JOINTS |= {f"{side}_thigh": (s * .16, 1.16, -.66), f"{side}_shin": (s * .235, .71, -.47), f"{side}_foot": (s * .20, .17, -.79)}
    TOES[f"{side} hind"] = (s * .22, 0, -.48)
names = list(JOINTS)
index = {name: i for i, name in enumerate(names)}

# ---- shapes: (kind, bone, how soft it joins, numbers) ----
S = []


def ball(bone, at, size, tilt=0.0, soft=0.09):
    S.append(("ball", bone, soft, np.array(at, float), np.array(size, float), tilt))


def limb(bone, a, b, ra, rb, soft=0.05):
    S.append(("limb", bone, soft, np.array(a, float), np.array(b, float), ra, rb))


ball("hips", (0, 1.27, -.66), (.35, .42, .37))
ball("loin", (0, 1.25, -.36), (.385, .49, .42))
ball("back", (0, 1.20, -.05), (.405, .51, .42))
ball("back", (0, 1.21, .24), (.395, .515, .40))
ball("chest", (0, 1.24, .50), (.355, .46, .36))
ball("chest", (0, 1.60, .42), (.20, .20, .31), soft=.14)  # The hump of a brown bear.
limb("neck", (0, 1.47, .62), (0, 1.50, .92), .33, .265, .12)
limb("nape", (0, 1.50, .92), (0, 1.52, 1.12), .265, .215, .10)
ball("head", (0, 1.555, 1.20), (.205, .185, .205), soft=.06)
ball("head", (0, 1.50, 1.15), (.225, .165, .165), soft=.06)
limb("head", (0, 1.50, 1.32), (0, 1.468, 1.535), .124, .09, .05)
ball("head", (0, 1.468, 1.59), (.06, .05, .05), soft=.02)
limb("jaw", (0, 1.415, 1.26), (0, 1.392, 1.485), .092, .06, .025)
for s in (1, -1):
    side = "R" if s > 0 else "L"
    ball("head", (s * .155, 1.725, 1.135), (.068, .075, .034), soft=.03)
    ball("head", (s * .082, 1.605, 1.345), (.05, .035, .05), soft=.04)
    ball(f"{side}_blade", (s * .205, 1.36, .52), (.165, .27, .22), soft=.10)
    ball(f"{side}_arm", (s * .235, 1.03, .60), (.165, .25, .20), soft=.10)
    limb(f"{side}_forearm", (s * .235, .80, .475), (s * .205, .42, .54), .165, .125, .07)
    limb(f"{side}_forearm", (s * .205, .42, .54), (s * .19, .19, .575), .128, .115, .05)
    ball(f"{side}_paw", (s * .185, .10, .64), (.125, .085, .15), soft=.05)
    ball(f"{side}_paw", (s * .185, .07, .74), (.125, .066, .115), soft=.04)
    ball(f"{side}_thigh", (s * .20, 1.12, -.66), (.20, .36, .32), soft=.10)
    limb(f"{side}_thigh", (s * .235, .98, -.58), (s * .235, .74, -.49), .215, .165, .08)
    limb(f"{side}_shin", (s * .235, .72, -.50), (s * .205, .42, -.66), .155, .112, .06)
    limb(f"{side}_shin", (s * .205, .42, -.66), (s * .20, .19, -.77), .112, .098, .05)
    ball(f"{side}_foot", (s * .205, .10, -.76), (.10, .092, .105), soft=.05)
    limb(f"{side}_foot", (s * .205, .095, -.76), (s * .22, .075, -.50), .088, .078, .05)
    ball(f"{side}_foot", (s * .22, .062, -.47), (.118, .058, .10), soft=.04)
    for toe in range(5):
        x = s * .185 + (toe - 2) * .046
        limb(f"{side}_paw", (x, .062, .80), (x, .05, .845 - abs(toe - 2) * .012), .032, .026, .012)
        x = s * .22 + (toe - 2) * .044
        limb(f"{side}_foot", (x, .058, -.42), (x, .046, -.375 - abs(toe - 2) * .012), .031, .024, .012)
ball("hips", (0, 1.36, -1.02), (.06, .10, .06), soft=.04)


def far(shape, p):
    if shape[0] == "ball":
        q = (p - shape[3]) / shape[4]
        k = np.linalg.norm(q, axis=1)
        g = np.linalg.norm(q / shape[4], axis=1)
        return k * (k - 1) / np.maximum(g, 1e-6)
    a, b, ra, rb = shape[3:7]
    t = np.clip((p - a) @ (b - a) / ((b - a) @ (b - a)), 0, 1)
    return np.linalg.norm(p - a - t[:, None] * (b - a), axis=1) - (ra + (rb - ra) * t)


def body(p):
    d = np.full(len(p), 9.0)
    for shape in S:
        e, k = far(shape, p), shape[2]
        m = np.clip(.5 + .5 * (d - e) / k, 0, 1)
        d = d + (e - d) * m - k * m * (1 - m)
    return d


# ---- skin ----
STEP = .0165
low, high = np.array([-.62, -.03, -1.2]), np.array([.62, 1.95, 1.75])
axes = [np.arange(l, h, STEP) for l, h in zip(low, high)]
grid = np.stack(np.meshgrid(*axes, indexing="ij"), -1).reshape(-1, 3)
field = np.concatenate([body(part) for part in np.array_split(grid, 40)]).reshape([len(a) for a in axes])
points, faces, _, _ = measure.marching_cubes(field, 0.0, spacing=(STEP,) * 3)
points = points + low
faces = faces[:, ::-1] if np.einsum("ij,ij->i", points[faces[:, 0]], np.cross(points[faces[:, 1]], points[faces[:, 2]])).sum() < 0 else faces
points, faces = fast_simplification.simplify(points.astype(np.float32), faces.astype(np.int32), target_count=11000)
points = points.astype(float)


def outward(p, e=.006):
    g = np.stack([body(p + d) - body(p - d) for d in np.eye(3) * e], -1)
    return g / np.maximum(np.linalg.norm(g, axis=1, keepdims=True), 1e-9)


# ---- colours ----
def noise(p, scale, seed):
    r = np.random.default_rng(seed)
    cube = r.random((32, 32, 32))
    return map_coordinates(cube, (np.asarray(p) * scale).T % 32, order=1, mode="grid-wrap")


def lay(p, n):
    """Which way the hair lies: to the back, and down on the sides and legs."""
    w = np.zeros_like(p)
    head = np.clip((p[:, 2] - 1.0) / .3, 0, 1)
    leg = np.clip((.95 - p[:, 1]) / .25, 0, 1)
    w[:, 2] = -1 + .9 * leg
    w[:, 1] = -.35 - .9 * leg + .25 * head
    w -= n * np.einsum("ij,ij->i", w, n)[:, None]
    return w / np.maximum(np.linalg.norm(w, axis=1, keepdims=True), 1e-9)


def colour(p, n):
    """Brown bear: dark legs, lighter back and shoulders, pale muzzle."""
    base = np.array([[.205, .118, .062]]) * np.ones((len(p), 1))
    mix = lambda c, a: base + (np.array([c]) - base) * np.clip(a, 0, 1)[:, None]
    base = mix((.085, .05, .031), (.85 - p[:, 1]) / .45)
    base = mix((.33, .20, .105), (p[:, 1] - 1.35) / .4 * (.35 + .65 * noise(p, 5, 1)) * (p[:, 2] < 1.05) * .8)
    base = mix((.27, .165, .092), np.clip((p[:, 2] - 1.0) / .15, 0, 1) * .5)
    snout = np.clip((p[:, 2] - 1.31) / .09, 0, 1)
    base = mix((.36, .245, .15), snout * .75)
    base *= (.72 + .5 * noise(p, 9, 2) * noise(p, 3, 3) + .22 * noise(p, 26, 4))[:, None]
    nose = np.linalg.norm((p - (0, 1.482, 1.63)) / (.056, .042, .045), axis=1) < 1.05
    base[nose] = (.017, .014, .013)
    mouth = (np.abs(p[:, 1] - (1.422 - .02 * (p[:, 2] - 1.4) - 1.3 * np.clip(1.46 - p[:, 2], 0, 1) ** 2)) < .006) & (p[:, 2] > 1.37)
    base[mouth] = (.02, .012, .01)
    inner = np.linalg.norm((np.abs(p) * [1, 1, 1] - (.155, 1.725, 1.172)) / (.043, .05, .03), axis=1) < 1
    base[inner] *= .45
    for s in (1, -1):
        eye = np.linalg.norm(p - (s * .089, 1.598, 1.388), axis=1)
        base[eye < .026] = (.022, .015, .011)
    base[p[:, 1] < .022] = (.035, .028, .025)
    return base


mapped, faces, uv = xatlas.parametrize(points.astype(np.float32), faces.astype(np.uint32))
points, faces = points[mapped], faces.astype(int)
uv = uv.astype(float)
uv[:, 1] = uv[:, 1] / max(1, uv[:, 1].max()) * (SIZE - STRIP - 8) / SIZE + (STRIP + 4) / SIZE
uv[:, 0] = np.clip(uv[:, 0], 2 / SIZE, 1 - 2 / SIZE)
normals = outward(points)

# Where every pixel lies on the bear.
place = np.full((SIZE, SIZE, 3), np.nan)
for f in faces:
    t = uv[f] * SIZE - .5
    x0, y0 = np.floor(t.min(0)).astype(int) - 1
    x1, y1 = np.ceil(t.max(0)).astype(int) + 2
    gx, gy = np.meshgrid(np.arange(max(x0, 0), min(x1, SIZE)), np.arange(max(y0, 0), min(y1, SIZE)))
    (ax, ay), (bx, by), (cx, cy) = t
    den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
    if abs(den) < 1e-9:
        continue
    a = ((by - cy) * (gx - cx) + (cx - bx) * (gy - cy)) / den
    b = ((cy - ay) * (gx - cx) + (ax - cx) * (gy - cy)) / den
    inside = (a > -.08) & (b > -.08) & (a + b < 1.08)
    place[gy[inside], gx[inside]] = a[inside][:, None] * points[f[0]] + b[inside][:, None] * points[f[1]] + (1 - a - b)[inside][:, None] * points[f[2]]
known = ~np.isnan(place[..., 0])
where = place[known]
away = outward(where)
along = lay(where, away)
# Hair: noise that is stretched along the way it lies.
hair = np.zeros(len(where))
for step in np.linspace(-.035, .035, 15):
    hair += noise(where + along * step, 210, 5) * .6 + noise(where + along * step, 95, 6) * .4
hair = (hair - hair.mean()) / hair.std()
smooth = (where[:, 2] > 1.52) | (where[:, 1] < .022)
hair[smooth] *= .25
tint = colour(where, away) * np.clip(1 + .27 * hair, .3, 1.9)[:, None]
picture, bumps = np.zeros((SIZE, SIZE, 3)), np.zeros((SIZE, SIZE))
picture[known], bumps[known] = tint, hair
nearest = distance_transform_edt(~known, return_distances=False, return_indices=True)
picture, bumps = picture[tuple(nearest)], bumps[tuple(nearest)]

# Single tufts, so that the outline is shaggy: thin blades that need no see-through material.
corners = points[faces]
area = np.linalg.norm(np.cross(corners[:, 1] - corners[:, 0], corners[:, 2] - corners[:, 0]), axis=1)
middle = corners.mean(1)
furry = area * (middle[:, 1] > .13) * np.where(middle[:, 2] > 1.13, 1.5, 1.0) * (middle[:, 2] < 1.36)
COUNT = 21000
chosen = rng.choice(len(faces), COUNT, p=furry / furry.sum())
r = np.sort(rng.random((COUNT, 2)), axis=1)
root = corners[chosen, 0] * r[:, :1] + corners[chosen, 1] * (r[:, 1:] - r[:, :1]) + corners[chosen, 2] * (1 - r[:, 1:])
n = outward(root)
flow = lay(root, n) + rng.normal(0, .22, root.shape)
short = np.clip((root[:, 2] - .95) / .2, 0, 1)
ears = (root[:, 1] > 1.68) & (root[:, 2] > 1.05)
length = (.105 + .06 * rng.random(COUNT)) * (1 - .62 * short) * np.where(root[:, 1] < .55, .6, 1)
length *= np.where(ears, .45, 1)
length *= 1 + .5 * ((root[:, 1] < 1.0) & (np.abs(root[:, 0]) < .3) & (np.abs(root[:, 2]) < .5))
flow /= np.linalg.norm(flow, axis=1, keepdims=True)
tip = root + (flow * .93 + n * .22) * length[:, None]
wide = np.cross(flow, n)
wide *= (.0065 + .005 * rng.random(COUNT) * (1 - .5 * short))[:, None] / np.linalg.norm(wide, axis=1, keepdims=True)
sunk = root - n * .008
tufts = np.stack([sunk - wide, tip, sunk + wide], 1).reshape(-1, 3)
tuft_normals = np.repeat(n, 3, 0) + np.repeat(flow, 3, 0) * .25
tuft_normals /= np.linalg.norm(tuft_normals, axis=1, keepdims=True)
shades = 128
of_root = colour(root, n)
order = np.argsort(of_root.sum(1))
column = np.empty(COUNT, int)
column[order] = np.arange(COUNT) * shades // COUNT
for c in range(shades):
    mean = of_root[column == c].mean(0)
    ramp = np.linspace(.62, 1.42, STRIP)[:, None] * mean
    picture[:STRIP, c * SIZE // shades:(c + 1) * SIZE // shades] = ramp[:, None]
bumps[:STRIP + 2] = 0
u = (column + .5) / shades
tuft_uv = np.stack([np.stack([u, np.full(COUNT, .12 * STRIP / SIZE)], -1), np.stack([u, np.full(COUNT, .93 * STRIP / SIZE)], -1), np.stack([u, np.full(COUNT, .12 * STRIP / SIZE)], -1)], 1).reshape(-1, 2)

# Eyes and claws.
extra_p, extra_n, extra_uv, extra_f = [], [], [], []
picture[STRIP - 14:STRIP, SIZE - 60:SIZE - 30] = (.012, .008, .006)
picture[STRIP - 14:STRIP, SIZE - 30:] = (.16, .125, .085)
DARK, HORN = ((SIZE - 45) / SIZE, (STRIP - 7) / SIZE), ((SIZE - 15) / SIZE, (STRIP - 7) / SIZE)


def add(p, nn, f, at):
    start = sum(len(x) for x in extra_p)
    extra_p.append(p), extra_n.append(nn), extra_f.append(np.array(f) + start), extra_uv.append(np.tile(at, (len(p), 1)))


for s in (1, -1):
    la, lo = np.meshgrid(np.linspace(0, np.pi, 7), np.linspace(0, 2 * np.pi, 11), indexing="ij")
    d = np.stack([np.sin(la) * np.cos(lo), np.cos(la), np.sin(la) * np.sin(lo)], -1).reshape(-1, 3)
    f = [q for i in range(6) for j in range(10) for q in ((i * 11 + j, i * 11 + j + 1, i * 11 + j + 11), (i * 11 + j + 1, i * 11 + j + 12, i * 11 + j + 11))]
    add(d * .0165 + (s * .089, 1.598, 1.383), d, f, DARK)
    for front in (True, False):
        for toe in range(5):
            x = s * (.185 if front else .22) + (toe - 2) * (.046 if front else .044)
            z = (.868 if front else -.355) - abs(toe - 2) * .012
            long = .075 if front else .045
            ring = [np.array([np.cos(a) * .0125, np.sin(a) * .015, 0]) for a in np.linspace(0, 2 * np.pi, 6)[:-1]]
            at = np.array([x, .052, z])
            p = np.array([at + q for q in ring] + [at + q * .7 + (0, -.006, long * .55) for q in ring] + [at + (0, -.036, long)])
            nn = np.array(ring + ring + [np.array([0, 0, .02])])
            nn /= np.linalg.norm(nn, axis=1, keepdims=True)
            f = [q for j in range(5) for q in ((j, (j + 1) % 5, j + 5), ((j + 1) % 5, (j + 1) % 5 + 5, j + 5), (j + 5, (j + 1) % 5 + 5, 10))]
            add(p, nn, f, HORN)
extra_p, extra_n, extra_uv, extra_f = map(np.concatenate, (extra_p, extra_n, extra_uv, extra_f))


# ---- which bone moves what ----
def weigh(p):
    d = np.stack([far(shape, p) for shape in S], 1)
    w = np.zeros((len(p), len(names)))
    share = np.exp(-(d - d.min(1, keepdims=True)) / .042)
    for i, shape in enumerate(S):
        w[:, index[shape[1]]] = np.maximum(w[:, index[shape[1]]], share[:, i])
        # A leg never moves the other one.
    for i, bone in enumerate(names):
        side = {"R_": 1, "L_": -1}.get(bone[:2])
        if side:
            w[:, i] *= np.clip(.5 + side * p[:, 0] / .06, 0, 1)
    return w / w.sum(1, keepdims=True)


weights = weigh(points)
# Smoother joints: the mean of what is near.
near = cKDTree(points).query(points, 14)[1]
for _ in range(4):
    weights = weights * .4 + weights[near].mean(1) * .6
tuft_weights = np.repeat(weights[cKDTree(points).query(root)[1]], 3, 0)
extra_weights = weights[cKDTree(points).query(extra_p)[1]]
for i, p in enumerate(extra_p):
    if p[1] < .2:
        extra_weights[i] = 0
        extra_weights[i, index[("R" if p[0] > 0 else "L") + ("_paw" if p[2] > 0 else "_foot")]] = 1
    else:
        extra_weights[i] = np.eye(len(names))[index["head"]]

skin = len(points)
P = np.concatenate([points, extra_p, tufts])
N = np.concatenate([normals, extra_n, tuft_normals])
UV = np.concatenate([uv, extra_uv, tuft_uv])
W = np.concatenate([weights, extra_weights, tuft_weights])
first = skin + len(extra_p)
blades = np.arange(COUNT * 3).reshape(-1, 3) + first
F = np.concatenate([faces, extra_f + skin])
# All triangles the same way round as Unity wants them (clockwise from outside), tufts from both sides.
c = np.cross(P[F[:, 1]] - P[F[:, 0]], P[F[:, 2]] - P[F[:, 0]])
flip = np.einsum("ij,ij->i", c, N[F].mean(1)) < 0
F[flip] = F[flip][:, ::-1]
both = np.concatenate([blades, blades[:, ::-1]])

top = np.argsort(-W, axis=1)[:, :4]
tw = np.take_along_axis(W, top, 1)
tw /= tw.sum(1, keepdims=True)
tw[tw <= .004] = 0
top = np.where(tw > 0, top, 0)
tw /= tw.sum(1, keepdims=True)

# ---- files ----
data = bytearray()
data += struct.pack("<4sHHIII", b"BEAR", 2, len(names), len(P), F.size, both.size)
for name in names:
    data += struct.pack("<B", len(name)) + name.encode() + np.array(JOINTS[name], "<f4").tobytes()
data += np.array(list(TOES.values()), "<f4").tobytes()
data += P.astype("<f4").tobytes()
data += np.round(N * 127).astype(np.int8).tobytes()
data += np.round(UV * 65535).astype("<u2").tobytes()
data += top.astype(np.uint8).tobytes() + np.round(tw * 255).astype(np.uint8).tobytes()
data += F.astype("<u4").tobytes() + both.astype("<u4").tobytes()
with open(f"{out}/bear.bin", "wb") as file:
    file.write(gzip.compress(bytes(data), 9, mtime=0))


def show(linear):
    v = np.clip(linear, 0, 1)
    return np.round(np.where(v < .0031308, v * 12.92, 1.055 * v ** (1 / 2.4) - .055) * 255).astype(np.uint8)


# Unity counts the rows of a picture from below.
Image.fromarray(show(picture)[::-1]).save(f"{out}/bear-colour.jpg", quality=88)
soft = gaussian_filter(bumps, .7)
dy, dx = np.gradient(soft)
normal = np.stack([-dx * .55, -dy * .55, np.ones_like(dx)], -1)
normal /= np.linalg.norm(normal, axis=2, keepdims=True)
Image.fromarray(np.round((normal * .5 + .5) * 255).astype(np.uint8)[::-1]).save(f"{out}/bear-bumps.jpg", quality=88)
print(f"{len(P)} points, {len(F)} triangles and {len(both)} of tufts, {len(names)} bones, {len(data)} bytes unpacked")
