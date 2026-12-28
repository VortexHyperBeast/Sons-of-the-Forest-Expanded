#!/usr/bin/env python3
"""Prints how the game sets up torches and fires: item data of torch and lighter, and every prefab with a fire on it.
Read from the free dedicated server, printed as short lines ("AI ..."), nothing is kept.
  torch-lookup.py <server folder>"""
import collections, glob, os, re, struct, sys
import UnityPy
from UnityPy.helpers.TypeTreeGenerator import TypeTreeGenerator

root = sys.argv[1]
data = glob.glob(os.path.join(root, "*_Data"))[0]
version = next(iter(UnityPy.load(os.path.join(data, "globalgamemanagers")).files.values())).unity_version
for kind in ("AssetsTools", "AssetRipper", "AssetStudio"):
    try:
        gen = TypeTreeGenerator(version, kind)
        gen.load_local_game(root)
        gen.get_nodes_up("Sons.Construction", "Construction.CookingFireNew")
        break
    except Exception as e:
        print("AI cannot read with", kind, e)
files = [os.path.join(data, f) for f in ("globalgamemanagers.assets", "resources.assets")] + glob.glob(os.path.join(data, "sharedassets*.assets"))
env = UnityPy.load(*[f for f in files if os.path.exists(f)])
env.typetree_generator = gen
scripts, objects, wanted, counts = {}, {}, [], collections.Counter()
WANTED = {"CookingFireNew", "TorchWeaponController", "ItemData", "FireStructure", "StructureRecipe", "ElementProfile", "PropDefinition", "PlasmaLighterController"}


def deref(owner, p):
    if not p or not p.get("m_PathID"):
        return None
    file = owner.assets_file
    if p["m_FileID"]:
        name = os.path.basename(file.externals[p["m_FileID"] - 1].path).lower()
        file = next((f for n, f in env.cab.items() if n.lower() == name), None) if hasattr(env, "cab") else None
        if file is None:
            return None
    return file.objects.get(p["m_PathID"])


for obj in env.objects:
    if obj.type.name != "MonoBehaviour":
        continue
    try:
        mono = obj.parse_monobehaviour_head()
        key = (obj.assets_file.name, mono.m_Script.m_FileID, mono.m_Script.m_PathID)
        if key not in scripts:
            scripts[key] = mono.m_Script.deref_parse_as_object().m_ClassName
        counts[scripts[key]] += 1
        if scripts[key] in WANTED or "ighter" in scripts[key]:
            wanted.append((scripts[key], obj))
    except Exception as e:
        counts[type(e).__name__] += 1
print("AI found", collections.Counter(k for k, _ in wanted))


def go_of(obj):
    return deref(obj, obj.parse_as_dict().get("m_GameObject"))


def parts(go):
    """Transform, names of the scripts and types on one object."""
    out, transform = [], None
    for c in go.parse_as_dict()["m_Component"]:
        o = deref(go, c.get("component"))
        if o is None:
            continue
        if o.type.name in ("Transform", "RectTransform"):
            transform = o
        elif o.type.name == "MonoBehaviour":
            mono = o.parse_monobehaviour_head()
            out.append(scripts.get((o.assets_file.name, mono.m_Script.m_FileID, mono.m_Script.m_PathID), "?"))
        elif o.type.name == "Light":
            d = o.parse_as_dict()
            out.append(f"Light(type {d.get('m_Type')} int {d.get('m_Intensity'):.4g} range {d.get('m_Range'):.4g} shadows {d.get('m_Shadows', {}).get('m_Type')} on {d.get('m_Enabled')})")
        else:
            out.append(o.type.name)
    return transform, out


def show(go, depth=0, limit=7):
    transform, names = parts(go)
    t = transform.parse_as_dict()
    d = go.parse_as_dict()
    p, r, s = t["m_LocalPosition"], t["m_LocalRotation"], t["m_LocalScale"]
    v = lambda a, k: " ".join(f"{a[x]:.3g}" for x in k)
    print(f"AI {'  ' * depth}- {d['m_Name']}{'' if d['m_IsActive'] else ' (off)'} [{', '.join(names)}] pos {v(p, 'xyz')} rot {v(r, 'xyzw')}{'' if abs(s['x'] - 1) < .001 else ' scale ' + v(s, 'xyz')}")
    if depth >= limit:
        return
    for c in t["m_Children"]:
        o = deref(transform, c)
        if o is not None:
            show(deref(o, o.parse_as_dict()["m_GameObject"]), depth + 1, limit)


def path(go):
    names = []
    while go is not None:
        names.append(go.parse_as_dict()["m_Name"])
        transform, _ = parts(go)
        up = deref(transform, transform.parse_as_dict()["m_Father"])
        go = deref(up, up.parse_as_dict()["m_GameObject"]) if up is not None else None
    return "/".join(reversed(names))


def plain(value, depth=0):
    if isinstance(value, dict):
        if set(value) == {"m_FileID", "m_PathID"}:
            return "->" if value["m_PathID"] else "none"
        return "{" + " ".join(f"{k}={plain(v, depth + 1)}" for k, v in value.items()) + "}" if depth < 3 else "{..}"
    if isinstance(value, list):
        return f"[{len(value)}" + (": " + ",".join(plain(v, depth + 1) for v in value[:8]) if value else "") + "]"
    return f"{value:.4g}" if isinstance(value, float) else str(value)[:80]


def head_go(obj):
    p = obj.parse_monobehaviour_head().m_GameObject
    return deref(obj, {"m_FileID": p.m_FileID, "m_PathID": p.m_PathID})


def root_of(go):
    while True:
        transform, _ = parts(go)
        up = deref(transform, transform.parse_as_dict()["m_Father"])
        if up is None:
            return go
        go = deref(up, up.parse_as_dict()["m_GameObject"])


def texts(raw):
    """Readable words in the raw data, for types whose layout cannot be read."""
    return re.findall(rb"[A-Za-z_][A-Za-z0-9_ /:.]{3,60}", raw)


print("AI unread", {k: n for k, n in counts.items() if n and k in ("KeyError", "FileNotFoundError", "ValueError", "AttributeError", "AssertionError", "EOFError", "TypeError")}, "types", len(counts))
print("AI names", ", ".join(sorted(k for k in counts if re.search("fire|torch|lighter|burn|flash|light", k, re.I))))
shown = set()
for kind, obj in wanted:
    try:
        if kind in ("CookingFireNew", "TorchWeaponController", "PlasmaLighterController"):
            go = head_go(obj)
            print("AI ##", kind, path(go))
            root = root_of(go)
            if root.path_id not in shown:
                shown.add(root.path_id)
                show(root, 0, 6)
        elif kind == "ItemData":
            title = obj.parse_monobehaviour_head().m_Name
            if re.search("torch|lighter|flashl|skulllamp", title, re.I):
                raw = obj.get_raw_data()
                print("AI ## item", title, [t.decode() for t in texts(raw)][:40])
                for i in range(0, len(raw) - 12, 4):
                    f, q = struct.unpack_from("<iq", raw, i)
                    if 0 <= f < 60 and q > 1000:
                        try:
                            o = deref(obj, {"m_FileID": f, "m_PathID": q})
                            if o is not None and o.type.name in ("Transform", "GameObject"):
                                go = o if o.type.name == "GameObject" else deref(o, o.parse_as_dict()["m_GameObject"])
                                print("AI item points at", i, path(go))
                                if go.path_id not in shown and re.search("torch|light", title, re.I):
                                    shown.add(go.path_id)
                                    show(go, 0, 6)
                        except Exception:
                            pass
        elif kind == "PropDefinition":
            title = obj.parse_monobehaviour_head().m_Name
            if re.search("torch|lighter|flashl", title, re.I):
                try:
                    print("AI ## prop", title, {k: plain(v) for k, v in obj.parse_as_dict().items() if not k.startswith("m_")})
                except Exception:
                    print("AI ## prop", title, texts(obj.get_raw_data()))
        elif kind == "StructureRecipe":
            title = obj.parse_monobehaviour_head().m_Name
            if re.search("torch|lamp|fire|light|chandel", title, re.I):
                print("AI ## recipe", title)
                if title == "WallTorchRecipe":
                    d = obj.parse_as_dict()
                    for field in ("_builtPrefab", "_structureNodePrefab"):
                        o = deref(obj, d[field])
                        if o is not None:
                            print("AI", field)
                            show(o if o.type.name == "GameObject" else deref(o, o.parse_as_dict()["m_GameObject"]), 0, 6)
        elif kind == "ElementProfile" and re.search("torch|fire", obj.parse_monobehaviour_head().m_Name, re.I):
            print("AI ## element", obj.parse_monobehaviour_head().m_Name)
    except Exception as e:
        print("AI failed", kind, obj.path_id, type(e).__name__, str(e)[:150])
