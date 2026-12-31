#!/usr/bin/env python3
"""Prints how the logs lie on the shoulder of the player and of the other players as others see them: places, sizes, the bones around
them and the clips of carrying. Read from the free dedicated server, printed as short lines ("AI ..."), nothing is kept.
  carry-lookup.py <server folder>"""
import collections, glob, os, re, struct, sys, zlib
import numpy as np
import UnityPy

root = sys.argv[1]
data = glob.glob(os.path.join(root, "*_Data"))[0]
files = [os.path.join(data, f) for f in ("globalgamemanagers.assets", "resources.assets")] + glob.glob(os.path.join(data, "sharedassets*.assets"))
files += [f for f in glob.glob(os.path.join(data, "level*")) if not f.endswith(".resS")]
env = UnityPy.load(*[f for f in files if os.path.exists(f)])
FILES = {os.path.basename(o.assets_file.name).lower(): o.assets_file for o in env.objects}
np.set_printoptions(precision=3, suppress=True)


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


def top_of(go):
    t = transform_of(go)
    while True:
        up = deref(t, tree(t)["m_Father"])
        if up is None:
            return go_of(t)
        t = up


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


def curves(obj):
    """The first frame of a clip: hash of the path below the animator to its place, turn and size."""
    clip = obj.parse_as_object()
    data = clip.m_MuscleClip.m_Clip.data
    values, streamed = {}, data.m_StreamedClip
    raw = b"".join(struct.pack("<I", v & 0xffffffff) for v in streamed.data)
    at, frames = 0, []
    while at + 8 <= len(raw):
        time, count = struct.unpack_from("<fi", raw, at)
        at += 8
        for _ in range(count):
            index, _, _, _, value = struct.unpack_from("<iffff", raw, at)
            at += 20
            if index not in values or time <= 0:
                values[index] = value
        frames.append(time)
    first = streamed.curveCount
    for i in range(data.m_DenseClip.m_CurveCount):
        values[first + i] = data.m_DenseClip.m_SampleArray[i]
    first += data.m_DenseClip.m_CurveCount
    for i, v in enumerate(data.m_ConstantClip.data):
        values[first + i] = v
    found, at, kinds = collections.defaultdict(dict), 0, collections.Counter()
    for b in clip.m_ClipBindingConstant.genericBindings:
        size = {1: 3, 2: 4, 3: 3, 4: 3}.get(b.attribute, 1) if b.typeID == 4 else 1
        kinds[(b.typeID, b.attribute if b.typeID == 4 else "other")] += 1
        if b.typeID == 4:
            found[b.path & 0xffffffff][b.attribute] = [values.get(at + i) for i in range(size)]
        at += size
    print("AI pose", obj.peek_name(), "curves", len(values), "of", at, dict(kinds), "frames", len(frames))
    return found


def posed(node, pose):
    node = dict(node)
    for attribute, field, names in ((1, "m_LocalPosition", "xyz"), (2, "m_LocalRotation", "xyzw"), (3, "m_LocalScale", "xyz")):
        if attribute in pose and None not in pose[attribute]:
            node[field] = dict(zip(names, pose[attribute]))
    return local(node)


def show(go, up, path, log, pose, held):
    """The bones and what lies on the shoulder, each with its matrix to the top."""
    t = transform_of(go)
    node, name = tree(t), go.peek_name()
    here = path + "/" + name if path is not None else ""
    m = up @ posed(node, pose.get(zlib.crc32(here[1:].encode()), {})) if here else np.eye(4)
    log = log or name == "HeldLogVisOverride"
    if log and "Mesh" in str([p.type.name for p in parts(go)]) and re.match("Log(Held|PlankHeld)", name):
        print("AI", held, "held", name, flat(m))
        bounds(go, m)
    elif re.fullmatch(r"(Hips|Spine\d?|Neck\d?|Head|(Left|Right)(UpLeg|Leg|Foot|Shoulder|Arm|ForeArm|Hand|HandMiddle[14]|HandWeapon)|LogHeldParent|MainCamNew|.*Cam(era)?.*)", name):
        print("AI", held, "bone", name, flat(m), "" if here and zlib.crc32(here[1:].encode()) in pose else "rest")
    for c in node["m_Children"]:
        child = deref(t, c)
        if child is not None:
            show(go_of(child), m, here, log, pose, held)


clips = {o.peek_name(): o for o in env.objects if o.type.name == "AnimationClip" and (o.peek_name() or "") in ("PlayerACarryLog", "PlayerACarrySplitLog")}
for obj in list(env.objects):
    if obj.type.name == "GameObject" and obj.peek_name() == "PlayerAnimator":
        top = top_of(obj).peek_name()
        print("AI ## animator below", top, obj.assets_file.name)
        for name, clip in clips.items():
            try:
                show(obj, np.eye(4), None, False, curves(clip), f"{top} {name}")
            except Exception as e:
                import traceback
                print("AI failed", traceback.format_exc().replace("\n", " | "))
