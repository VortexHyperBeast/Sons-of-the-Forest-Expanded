#!/usr/bin/env python3
"""Prints names of scenes, addressable assets and objects inside the free dedicated server that match a pattern.
Only names are printed ("AST ..."), nothing is kept.
  asset-lookup.py <server folder> <file with one regex per line; "tree <file regex> <regex>" prints the objects below matching ones,
  "roots <file regex>" the top objects of a scene, "keys <regex>" the names an addressable asset is loaded by and its bundles,
  "lights <file regex>" the numbers of its lights, camera and volumes,
  "texts <script class>" the readable texts and first numbers inside the data of such scripts>"""
import base64, collections, glob, json, os, re, struct, sys
import UnityPy

root = sys.argv[1]
lines = [l.strip() for l in open(sys.argv[2]) if l.strip() and not l.startswith("#")]
want = [re.compile(l, re.I) for l in lines if not l.startswith(("tree ", "roots ", "keys ", "texts ", "lights "))]
trees = [tuple(re.compile(p, re.I) for p in l.split(" ", 2)[1:]) for l in lines if l.startswith("tree ")]
roots = [re.compile(l[6:], re.I) for l in lines if l.startswith("roots ")]
keys = [re.compile(l[5:], re.I) for l in lines if l.startswith("keys ")]
lights = [re.compile(l[7:], re.I) for l in lines if l.startswith("lights ")]
texts = {l[6:].strip() for l in lines if l.startswith("texts ")}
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


def show_keys(made):
    """Which names lead to an asset, and which bundles it needs: out of the packed tables of the catalog."""
    key_data, bucket_data, entry_data = (base64.b64decode(made[n]) for n in ("m_KeyDataString", "m_BucketDataString", "m_EntryDataString"))
    ids = made["m_InternalIds"]

    def key(at):
        kind = key_data[at]
        if kind in (0, 1):
            size = struct.unpack_from("<i", key_data, at + 1)[0]
            return key_data[at + 5:at + 5 + size].decode("ascii" if kind == 0 else "utf-16-le", "replace")
        return struct.unpack_from("<i", key_data, at + 1)[0] if kind == 4 else f"kind {kind}"

    at, buckets = 4, []
    for _ in range(struct.unpack_from("<i", bucket_data)[0]):
        offset, count = struct.unpack_from("<ii", bucket_data, at)
        buckets.append((offset, struct.unpack_from(f"<{count}i", bucket_data, at + 8)))
        at += 8 + 4 * count
    entries = [struct.unpack_from("<7i", entry_data, 4 + 28 * i) for i in range(struct.unpack_from("<i", entry_data)[0])]
    names = collections.defaultdict(list)
    for offset, members in buckets:
        for m in members:
            names[m].append(key(offset))
    for i, entry in enumerate(entries):
        path = ids[entry[0]]
        if any(k.search(path) for k in keys):
            needs = [os.path.basename(ids[entries[e][0]].replace("\\", "/")) for e in buckets[entry[2]][1]] if entry[2] >= 0 else []
            print("AST keys", path, "|", ", ".join(str(n) for n in names[i]), "|", ", ".join(needs))


for catalog in glob.glob(os.path.join(data, "StreamingAssets", "**", "catalog*.*"), recursive=True):
    print("AST catalog", os.path.relpath(catalog, data), os.path.getsize(catalog))
    raw = open(catalog, "rb").read()
    if catalog.endswith(".json"):
        made = json.loads(raw)
        ids = made.get("m_InternalIds", [])
        if keys:
            show_keys(made)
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
        for obj in env.objects if texts else ():
            if obj.type.name != "MonoBehaviour":
                continue
            try:
                kind = obj.parse_monobehaviour_head().m_Script.deref_parse_as_object().m_ClassName
            except Exception:
                continue
            if kind in texts:
                raw = obj.get_raw_data()
                print("AST texts", base, obj.path_id, kind, obj.peek_name(), [m.decode() for m in re.findall(rb"[ -~]{4,}", raw)][:60], raw[:600 if len(raw) < 1500 else 0 if len(raw) > 60000 else 60000].hex())
        if any(r.search(base) for r in lights):
            print("AST lights files", base, [(i + 1, e.path) for i, e in enumerate(next(iter(env.objects)).assets_file.externals)])
            for obj in env.objects:
                if obj.type.name in ("Light", "Camera"):
                    node = obj.read_typetree()
                    print("AST lights", base, obj.type.name, obj.assets_file.objects[node["m_GameObject"]["m_PathID"]].peek_name(), {k: node[k] for k in ("m_Type", "m_Intensity", "m_Range", "m_Color", "near clip plane", "m_CullingMask") if k in node})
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
                if part.type.name == "SkinnedMeshRenderer":
                    bones = []
                    for b in node.m_Bones[:12]:
                        t = part.assets_file.objects.get(b.m_PathID)
                        bones.append(part.assets_file.objects[t.read_typetree()["m_GameObject"]["m_PathID"]].peek_name() if t else "?")
                    c, e = node.m_AABB.m_Center, node.m_AABB.m_Extent
                    extra = f" bones {len(node.m_Bones)} {bones} box ({c.x:.2f} {c.y:.2f} {c.z:.2f}) ({e.x:.2f} {e.y:.2f} {e.z:.2f})"
                else:
                    extra = ""
                if part.type.name == "MeshFilter":
                    return "mesh " + node.m_Mesh.deref_parse_as_object().m_Name
                names = []
                for m in node.m_Materials:
                    made = m.deref_parse_as_object()
                    try:
                        names.append(f"{made.m_Name}<{made.m_Shader.deref_parse_as_object().m_ParsedForm.m_Name}>")
                    except Exception as e:
                        names.append(f"{made.m_Name}<{type(e).__name__}>")
                return part.type.name + " " + " ".join(names) + extra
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
