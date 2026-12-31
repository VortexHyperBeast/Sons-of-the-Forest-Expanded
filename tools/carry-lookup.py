#!/usr/bin/env python3
"""Prints how the logs lie on the shoulder of the player and of the other players as others see them: places, sizes, the bones around
them and the clips of carrying. Read from the free dedicated server, printed as short lines ("AI ..."), nothing is kept.
  carry-lookup.py <server folder>"""
import collections, glob, os, re, sys
import numpy as np
import UnityPy

root = sys.argv[1]
data = glob.glob(os.path.join(root, "*_Data"))[0]
files = [os.path.join(data, f) for f in ("globalgamemanagers.assets", "resources.assets")] + glob.glob(os.path.join(data, "sharedassets*.assets"))
files += [f for f in glob.glob(os.path.join(data, "level*")) if not f.endswith(".resS")]
env = UnityPy.load(*[f for f in files if os.path.exists(f)])
scripts = {}
FILES = {os.path.basename(o.assets_file.name).lower(): o.assets_file for o in env.objects}
np.set_printoptions(precision=3, suppress=True)
WANTED = ("HeldOnlyItemController", "CoopHeldOnlyItemsController")
BONES = re.compile(r"(Head|Neck|Spine|Chest|Shoulder|Clavicle|Arm|Hand|Hips|Elbow|Wrist)[A-Za-z0-9_]*$", re.I)


def deref(owner, p):
    if not p or not p.get("m_PathID"):
        return None
    file = owner.assets_file
    if p["m_FileID"]:
        name = os.path.basename(file.externals[p["m_FileID"] - 1].path).lower()
        file = FILES.get(name)
    return file.objects.get(p["m_PathID"]) if file is not None else None


def tree(obj):
    return obj.read_typetree()


def parts(go):
    found = [deref(go, c["component"]) for c in tree(go)["m_Component"]]
    return [p for p in found if p is not None]


def transform_of(go):
    return next(p for p in parts(go) if p.type.name in ("Transform", "RectTransform"))


def go_of(part):
    return deref(part, tree(part)["m_GameObject"])


def local(t):
    p, q, s = t["m_LocalPosition"], t["m_LocalRotation"], t["m_LocalScale"]
    x, y, z, w = q["x"], q["y"], q["z"], q["w"]
    r = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
    m = np.eye(4)
    m[:3, :3] = r * [s["x"], s["y"], s["z"]]
    m[:3, 3] = p["x"], p["y"], p["z"]
    return m


def chain(go):
    """From the top down to this object: names and matrices to the top."""
    t, names, steps = transform_of(go), [], []
    while t is not None:
        node = tree(t)
        names.append(go_of(t).peek_name())
        steps.append(local(node))
        t = deref(t, node["m_Father"])
    m, places = np.eye(4), []
    for s in reversed(steps):
        m = m @ s
        places.append(m)
    return list(reversed(names)), places


def top_of(go):
    t = transform_of(go)
    while True:
        up = deref(t, tree(t)["m_Father"])
        if up is None:
            return go_of(t)
        t = up


def script(obj):
    mono = obj.parse_monobehaviour_head()
    key = (obj.assets_file.name, mono.m_Script.m_FileID, mono.m_Script.m_PathID)
    if key not in scripts:
        scripts[key] = mono.m_Script.deref_parse_as_object().m_ClassName
    return scripts[key], mono.m_GameObject


def flat(m):
    return " ".join(f"{v:.4f}" for v in m[:3].ravel())


def bounds(go, m):
    for p in parts(go):
        if p.type.name == "MeshFilter":
            try:
                mesh = p.parse_as_object().m_Mesh.deref_parse_as_object()
                b = mesh.m_LocalAABB
                print("AI box", mesh.m_Name, "middle", b.m_Center.x, b.m_Center.y, b.m_Center.z, "half", b.m_Extent.x, b.m_Extent.y, b.m_Extent.z)
            except Exception as e:
                print("AI box", type(e).__name__, e)


def show(go, up, path, everything):
    """Every bone near the shoulders, and below what is called a log everything, with its matrix to the top."""
    t = transform_of(go)
    node, m, name = tree(t), up @ local(tree(t)), go.peek_name()
    log = everything or re.search(r"\blogs?\b|log[^a-z]|Log(?![a-z])|held", name)
    kinds = [p.type.name for p in parts(go) if p.type.name not in ("Transform", "MonoBehaviour")]
    if log or BONES.search(name) and "Finger" not in path:
        print("AI at", path + "/" + name, "on" if tree(go)["m_IsActive"] else "off", kinds, flat(m))
    if log:
        bounds(go, m)
    for c in node["m_Children"]:
        child = deref(t, c)
        if child is not None:
            show(go_of(child), m, (path + "/" + name)[-90:], bool(log) and "Mesh" not in str(kinds))


done = set()
counts = collections.Counter()
for obj in list(env.objects):
    if obj.type.name == "MonoBehaviour":
        try:
            kind, where = script(obj)
        except Exception as e:
            counts[type(e).__name__] += 1
            continue
        if kind not in WANTED:
            continue
        go = deref(obj, {"m_FileID": where.m_FileID, "m_PathID": where.m_PathID})
        try:
            names, _ = chain(go)
            top = top_of(go)
            print("AI ##", kind, "/".join(names), "in", obj.assets_file.name)
            key = (top.assets_file.name, top.path_id)
            if key not in done:
                done.add(key)
                show(top, np.eye(4), "", False)
        except Exception as e:
            print("AI failed", kind, type(e).__name__, e)
    elif obj.type.name in ("AnimationClip", "Avatar"):
        try:
            name = obj.peek_name() or ""
            if obj.type.name == "Avatar" and re.search("player", name, re.I) or re.search(r"(carry|carried|hold|held|idle|walk).*log|log.*(carry|carried|hold|held|idle|walk)", name, re.I):
                extra = ""
                if obj.type.name == "AnimationClip":
                    clip = obj.parse_as_object()
                    extra = (bool(clip.m_Legacy), clip.m_SampleRate, len(clip.m_ClipBindingConstant.genericBindings) if clip.m_ClipBindingConstant else None, clip.m_MuscleClipSize)
                print("AI clip", obj.type.name, name, obj.assets_file.name, obj.path_id, extra)
        except Exception as e:
            print("AI clip failed", type(e).__name__, e)
print("AI unread", dict(counts))
