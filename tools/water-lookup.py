#!/usr/bin/env python3
"""Prints where the island's flowing water is: every mesh collider on the layer Water that is not flat, with its size, heights
and how much of it slopes, and the river scripts (RamSpline) with their first and last points. Only numbers and names, nothing is kept.
  water-lookup.py <server folder>   (commit message with [assets] and [water])"""
import collections, glob, math, os, struct, sys
import UnityPy
from UnityPy.helpers.MeshHelper import MeshHandler

WATER = 4


def turn(q, v):
    x, y, z, w = q
    t = (2 * (y * v[2] - z * v[1]), 2 * (z * v[0] - x * v[2]), 2 * (x * v[1] - y * v[0]))
    return (v[0] + w * t[0] + y * t[2] - z * t[1], v[1] + w * t[1] + z * t[0] - x * t[2], v[2] + w * t[2] + x * t[1] - y * t[0])


def main(root):
    data = glob.glob(os.path.join(root, "*_Data"))[0]
    files = glob.glob(os.path.join(data, "level*")) + glob.glob(os.path.join(data, "StreamingAssets", "**", "*.bundle"), recursive=True)
    for path in sorted(files):
        if path.endswith((".resS", ".resource")):
            continue
        try:
            look(path)
        except Exception as e:
            print("AST cannot read", os.path.basename(path), type(e).__name__, e)


def look(path):
    env, base = UnityPy.load(path), os.path.basename(path)
    total, waters, splines, layers = 0, 0, 0, collections.Counter()
    for obj in env.objects:
        kind = obj.type.name
        if kind == "MonoBehaviour":
            try:
                name = obj.parse_monobehaviour_head().m_Script.deref_parse_as_object().m_ClassName
            except Exception:
                continue
            if name in ("RamSpline", "LakePolygon"):
                splines += 1
                go, layer, chain = where(obj, obj.parse_monobehaviour_head().m_GameObject.m_PathID)
                print("AST spline", base, name, go, "layer", layer, "at", fmt(world(chain, (0, 0, 0))), points(obj.get_raw_data(), chain))
            continue
        if kind not in ("MeshCollider", "BoxCollider"):
            continue
        node = obj.read_typetree()
        go, layer, chain = where(obj, node["m_GameObject"]["m_PathID"])
        layers[layer] += 1
        if layer != WATER:
            continue
        waters += 1
        if kind == "BoxCollider":
            print("AST water box", base, go, fmt(world(chain, (0, 0, 0))), node["m_Size"])
            continue
        mesh = node["m_Mesh"]
        try:
            shape = obj.read().m_Mesh.deref_parse_as_object()
            handler = MeshHandler(shape)
            handler.process()
            spots = [world(chain, v) for v in handler.m_Vertices]
            area = slope_area = 0.0
            steepness = collections.Counter()
            best = []
            for group in handler.get_triangles():
                for a, b, c in group:
                    p, q, r = spots[a], spots[b], spots[c]
                    u, v = [q[i] - p[i] for i in range(3)], [r[i] - p[i] for i in range(3)]
                    n = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
                    size = math.sqrt(sum(i * i for i in n))
                    if size < 1e-6:
                        continue
                    flat = math.hypot(n[0], n[2]) / size
                    area += size / 2
                    steepness[0 if flat <= 0.005 else 1 if flat < 0.15 else 2] += size / 2
                    if 0.005 < flat < 0.15:
                        best.append((size / 2, [sum(s[i] for s in (p, q, r)) / 3 for i in range(3)]))
            low, high = [min(s[i] for s in spots) for i in range(3)], [max(s[i] for s in spots) for i in range(3)]
            best.sort(key=lambda b: -b[0])
            print("AST water", base, go, "enabled", node.get("m_Enabled"), "from", fmt(low), "to", fmt(high), f"rise {high[1] - low[1]:.1f}",
                  f"area flat {steepness[0]:.0f} river {steepness[1]:.0f} steep {steepness[2]:.0f}", "big at", " ".join(fmt(b[1]) for b in best[:3]))
        except Exception as e:
            print("AST water", base, go, fmt(world(chain, (0, 0, 0))), "no mesh:", type(e).__name__, e, mesh)
    if waters or splines:
        print("AST waters in", base, waters, "splines", splines, "layers", dict(layers))


def where(obj, path_id):
    """Name with parents, layer and the places of all parents."""
    objects = obj.assets_file.objects
    go = objects[path_id].read_typetree()
    names, chain = [go["m_Name"]], []
    at = next(objects[c["component"]["m_PathID"]] for c in go["m_Component"] if objects[c["component"]["m_PathID"]].type.name in ("Transform", "RectTransform"))
    while True:
        node = at.read_typetree()
        chain.append(node)
        up = node["m_Father"]["m_PathID"]
        if up == 0:
            break
        at = objects[up]
        names.append(objects[at.read_typetree()["m_GameObject"]["m_PathID"]].peek_name())
    return "/".join(reversed(names[:3])), go["m_Layer"], chain


def world(chain, v):
    v = tuple(v[:3])
    for node in chain:
        s, q, p = node["m_LocalScale"], node["m_LocalRotation"], node["m_LocalPosition"]
        v = turn((q["x"], q["y"], q["z"], q["w"]), (v[0] * s["x"], v[1] * s["y"], v[2] * s["z"]))
        v = (v[0] + p["x"], v[1] + p["y"], v[2] + p["z"])
    return v


def points(raw, chain):
    """The control points: the longest list of plausible Vector4 in the raw data."""
    longest = []
    for at in range(0, len(raw) - 20, 4):
        count = struct.unpack_from("<i", raw, at)[0]
        if not 2 <= count <= 2000 or at + 4 + 16 * count > len(raw) or count <= len(longest):
            continue
        made = [struct.unpack_from("<4f", raw, at + 4 + 16 * i) for i in range(count)]
        if all(all(abs(c) < 5000 for c in m) and 0.5 < m[3] < 200 for m in made):
            longest = made
    if not longest:
        return "no points"
    step = max(1, len(longest) // 8)
    return f"{len(longest)} points " + " ".join(fmt(world(chain, m)) + f"w{m[3]:.0f}" for m in longest[::step])


def fmt(v):
    return "(" + " ".join(f"{c:.0f}" if i != 1 else f"{c:.1f}" for i, c in enumerate(v)) + ")"


main(sys.argv[1])
