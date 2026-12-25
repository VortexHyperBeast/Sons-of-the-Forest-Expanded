#!/usr/bin/env python3
"""Prints names of scenes, addressable assets and objects inside the free dedicated server that match a pattern.
Only names are printed ("AST ..."), nothing is kept.
  asset-lookup.py <server folder> <file with one regex per line; "tree <file regex> <regex>" prints the objects below matching ones,
  "roots <file regex>" the top objects of a scene, "from <regex>" by which Resources path matching objects can be loaded>"""
import collections, glob, json, os, re, sys
import UnityPy

root = sys.argv[1]
lines = [l.strip() for l in open(sys.argv[2]) if l.strip() and not l.startswith("#")]
want = [re.compile(l, re.I) for l in lines if not l.startswith(("tree ", "roots ", "from "))]
trees = [tuple(re.compile(p, re.I) for p in l.split(" ", 2)[1:]) for l in lines if l.startswith("tree ")]
roots = [re.compile(l[6:], re.I) for l in lines if l.startswith("roots ")]
sources = [re.compile(l[5:], re.I) for l in lines if l.startswith("from ")]
MOST_TREES, MOST_DEEP, MOST_LINES = 4, 8, 260
data = glob.glob(os.path.join(root, "*_Data"))[0]


def base_is_menu(path):
    """The title, the options and the multiplayer menus."""
    return os.path.basename(path) in ("level1", "level3", "level4", "level5")


def hit(name):
    return any(w.search(name) for w in want)


main = UnityPy.load(os.path.join(data, "globalgamemanagers"))
print("AST managers", sorted({o.type.name for o in main.objects}))
for obj in main.objects:
    if obj.type.name == "BuildSettings":
        try:
            scenes = obj.read_typetree().get("scenes", [])
        except Exception as e:
            print("AST scenes by search:", type(e).__name__)
            scenes = [m.decode() for m in re.findall(rb"Assets/[ -~]+?\.unity", obj.get_raw_data())]
        for i, scene in enumerate(scenes):
            print("AST scene", i, scene)

def loadable(env, where):
    """What the game can load by a path: Resources folders and bundles keep a list of them."""
    for obj in env.objects:
        if obj.type.name in ("ResourceManager", "AssetBundle"):
            paths = sorted({p for p, _ in obj.read_typetree()["m_Container"]})
            print("AST loadable in", where, len(paths))
            for p in paths:
                if hit(p) or obj.type.name == "AssetBundle":
                    print("AST loadable", p)


loadable(main, "Resources")



def by_path():
    """Follows what every Resources path needs, down to the objects that were asked for."""
    import numpy as np
    paths = {}
    for obj in main.objects:
        if obj.type.name == "ResourceManager":
            for path, pointer in obj.read_typetree()["m_Container"]:
                name = main.file.externals[pointer["m_FileID"] - 1].path if pointer["m_FileID"] else ""
                if "resources.assets" in name:
                    paths[pointer["m_PathID"]] = path
    env = UnityPy.load(os.path.join(data, "resources.assets"))
    objects = {o.path_id: o for o in env.objects}
    ids = np.array(sorted(objects), dtype=np.int64)
    back = collections.defaultdict(list)
    for i, o in objects.items():
        if o.type.name in ("Texture2D", "Mesh", "AudioClip", "Shader", "AnimationClip", "ComputeShader", "TerrainData"):
            continue
        raw = o.get_raw_data()
        a = np.frombuffer(raw[:len(raw) // 4 * 4], dtype=np.int32).astype(np.int64)
        if len(a) < 3:
            continue
        to = ((a[1:-1] & 0xFFFFFFFF) | (a[2:] << 32))[a[:-2] == 0]
        for t in np.unique(to[np.isin(to, ids)]):
            back[int(t)].append(i)

    def name(i):
        try:
            return objects[i].type.name + ":" + (objects[i].peek_name() or "")
        except Exception:
            return objects[i].type.name

    for i, o in objects.items():
        if o.type.name not in ("GameObject", "Mesh") or not any(s.search(o.peek_name() or "") for s in sources):
            continue
        came, queue, found = {i: None}, collections.deque([i]), 0
        while queue and found < 6:
            at = queue.popleft()
            if at in paths:
                found += 1
                chain, x = [], at
                while x is not None:
                    chain.append(name(x))
                    x = came[x]
                print("AST from", name(i), i, "<-", paths[at], "|", " > ".join(chain))
                continue
            for b in back[at]:
                if b not in came:
                    came[b] = at
                    queue.append(b)
        print("AST from", name(i), i, "found", found, "looked at", len(came))


if sources:
    by_path()

for catalog in glob.glob(os.path.join(data, "StreamingAssets", "**", "catalog*.*"), recursive=True):
    print("AST catalog", os.path.relpath(catalog, data), os.path.getsize(catalog))
    raw = open(catalog, "rb").read()
    if catalog.endswith(".json"):
        ids = json.loads(raw).get("m_InternalIds", [])
    else:
        ids = {m.decode() for m in re.findall(rb"[ -~]{6,}", raw)}
    found = sorted(i for i in ids if hit(i))
    print("AST catalog entries", len(ids), "matching", len(found))
    for i in found[:400]:
        print("AST asset", i)

for path in sorted(glob.glob(os.path.join(data, "level*")) + glob.glob(os.path.join(data, "*.assets")) + glob.glob(os.path.join(data, "StreamingAssets", "**", "*.bundle"), recursive=True)):
    if path.endswith((".resS", ".resource")):
        continue
    try:
        env = UnityPy.load(path)
        if path.endswith(".bundle"):
            loadable(env, os.path.basename(path))
        if base_is_menu(path):
            for obj in env.objects:
                if obj.type.name == "Canvas":
                    c = obj.read_typetree()
                    go = obj.assets_file.objects[c["m_GameObject"]["m_PathID"]]
                    print("AST canvas", os.path.basename(path), go.peek_name(), "mode", c["m_RenderMode"], "order", c["m_SortingOrder"], "on" if c["m_Enabled"] else "off")
        kinds, printed = collections.defaultdict(set), 0
        for obj in env.objects:
            if obj.type.name in ("GameObject", "Mesh", "Material", "AnimationClip", "Shader", "VisualEffectAsset", "AudioClip", "Texture2D"):
                name = obj.peek_name() or ""
                if hit(name):
                    kinds[obj.type.name].add(name)
        for kind, names in kinds.items():
            print("AST in", os.path.basename(path), kind, len(names), ", ".join(sorted(names)[:80]))
        base = os.path.basename(path)
        here = [t for f, t in trees if f.search(base)]
        tops = any(r.search(base) for r in roots)
        if not here and not tops:
            continue
        scripts, lines_left = {}, [MOST_LINES]

        def script(part):
            """The class of a script, by its own name."""
            try:
                pointer = part.parse_monobehaviour_head().m_Script
                key = (pointer.m_FileID, pointer.m_PathID)
                if key not in scripts:
                    scripts[key] = pointer.deref_parse_as_object().m_ClassName
                return scripts[key]
            except Exception:
                return "script"

        def looks(part):
            """The materials and shaders of a renderer, or the mesh."""
            try:
                node = part.parse_as_object()
                if part.type.name == "MeshFilter":
                    return "mesh " + node.m_Mesh.deref_parse_as_object().m_Name
                names = []
                for m in node.m_Materials:
                    made = m.deref_parse_as_object()
                    try:
                        names.append(f"{made.m_Name}<{made.m_Shader.deref_parse_as_object().m_ParsedForm.m_Name}>")
                    except Exception as e:
                        names.append(f"{made.m_Name}<{type(e).__name__}>")
                return part.type.name + " " + " ".join(names)
            except Exception as e:
                return f"{part.type.name} {type(e).__name__}"

        def show(go, depth, deepest):
            node = go.read_typetree()
            parts, transform = [], None
            for c in node["m_Component"]:
                part = go.assets_file.objects.get(c["component"]["m_PathID"])
                if part is None:
                    continue
                parts.append(script(part) if part.type.name == "MonoBehaviour" else looks(part) if "Mesh" in part.type.name and "Collider" not in part.type.name else part.type.name)
                if part.type.name in ("Transform", "RectTransform"):
                    transform = part.read_typetree()
            if lines_left[0] <= 0:
                return
            lines_left[0] -= 1
            p = transform["m_LocalPosition"]
            print("AST tree", base, "  " * depth + node["m_Name"], "on" if node["m_IsActive"] else "off",
                  f'({p["x"]:.1f} {p["y"]:.1f} {p["z"]:.1f})', ",".join(parts[1:]))
            if depth < deepest:
                for child in transform["m_Children"]:
                    t = go.assets_file.objects.get(child["m_PathID"])
                    if t is not None:
                        show(go.assets_file.objects[t.read_typetree()["m_GameObject"]["m_PathID"]], depth + 1, deepest)

        if tops:
            for obj in env.objects:
                if obj.type.name in ("Transform", "RectTransform"):
                    node = obj.read_typetree()
                    if node["m_Father"]["m_PathID"] == 0:
                        show(obj.assets_file.objects[node["m_GameObject"]["m_PathID"]], 0, 1)
        for want_tree in here:
            for obj in env.objects:
                if obj.type.name == "GameObject" and want_tree.search(obj.peek_name() or "") and printed < MOST_TREES:
                    printed += 1
                    show(obj, 0, MOST_DEEP)
    except Exception as e:
        print("AST cannot read", os.path.basename(path), type(e).__name__, e)
