#!/usr/bin/env python3
"""Prints how the game sets up torches and fires: item data of torch and lighter, and every prefab with a fire on it.
Read from the free dedicated server, printed as short lines ("AI ..."), nothing is kept.
  torch-lookup.py <server folder>"""
import collections, glob, os, sys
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


for kind, obj in wanted:
    try:
        d = obj.parse_as_dict()
        if kind == "ItemData":
            if any(w in d["_name"].lower() for w in ("torch", "lighter", "flashlight", "skull")):
                print("AI ## item", {k: plain(v) for k, v in d.items() if v not in ([], None, "") and not k.startswith("m_")})
                for field in ("_heldPrefab", "_propPrefab") if d["_name"].lower() in ("torch", "lighter") or "plasma" in d["_name"].lower() else ():
                    t = deref(obj, d.get(field))
                    if t is not None:
                        print("AI prefab", d["_name"], field)
                        show(deref(t, t.parse_as_dict()["m_GameObject"]))
        elif kind == "CookingFireNew":
            print("AI ## fire", path(go_of(obj)), {k: plain(v) for k, v in d.items() if k in ("_startsLit", "_infinitePutOut", "_leanToLight", "_fuel", "_cookingSurface", "_fuelSources", "_sprinklerPutOutRate", "_saveData", "_temperatureModifierVolume")})
        elif kind in ("FireStructure", "TorchWeaponController", "PlasmaLighterController") or "ighter" in kind:
            print("AI ##", kind, path(go_of(obj)) if d.get("m_GameObject", {}).get("m_PathID") else d.get("m_Name"), {k: plain(v) for k, v in d.items() if not k.startswith("m_")})
        elif "orch" in str(d.get("m_Name")) or "orch" in str(d.get("_displayName", "")):
            print("AI ##", kind, d.get("m_Name"), {k: plain(v) for k, v in d.items() if not k.startswith("m_")})
    except Exception as e:
        print("AI failed", kind, obj.path_id, type(e).__name__, str(e)[:150])
