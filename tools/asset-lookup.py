#!/usr/bin/env python3
"""Prints names of scenes, addressable assets and objects inside the free dedicated server that match a pattern.
Only names are printed ("AST ..."), nothing is kept.
  asset-lookup.py <server folder> <file with one regex per line; "tree <regex>" prints the objects below matching ones>"""
import collections, glob, json, os, re, sys
import UnityPy

root = sys.argv[1]
lines = [l.strip() for l in open(sys.argv[2]) if l.strip() and not l.startswith("#")]
want = [re.compile(l, re.I) for l in lines if not l.startswith("tree ")]
trees = [re.compile(l[5:], re.I) for l in lines if l.startswith("tree ")]
data = glob.glob(os.path.join(root, "*_Data"))[0]


def hit(name):
    return any(w.search(name) for w in want)


main = UnityPy.load(os.path.join(data, "globalgamemanagers"))
for obj in main.objects:
    if obj.type.name == "BuildSettings":
        for i, scene in enumerate(obj.read_typetree().get("scenes", [])):
            print("AST scene", i, scene)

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

for path in sorted(glob.glob(os.path.join(data, "level*")) + glob.glob(os.path.join(data, "*.assets"))):
    if path.endswith((".resS", ".resource")):
        continue
    try:
        env = UnityPy.load(path)
        kinds, printed = collections.defaultdict(set), 0
        for obj in env.objects:
            if obj.type.name in ("GameObject", "Mesh", "Material", "AnimationClip", "Shader", "VisualEffectAsset", "AudioClip", "Texture2D"):
                name = obj.peek_name() or ""
                if hit(name):
                    kinds[obj.type.name].add(name)
        for kind, names in kinds.items():
            print("AST in", os.path.basename(path), kind, len(names), ", ".join(sorted(names)[:80]))
        for obj in env.objects:
            if not trees or obj.type.name != "GameObject" or not any(t.search(obj.peek_name() or "") for t in trees) or printed > 12:
                continue
            printed += 1

            def show(go, depth):
                node = go.read_typetree()
                parts, transform = [], None
                for c in node["m_Component"]:
                    part = go.assets_file.objects.get(c["component"]["m_PathID"])
                    if part is None:
                        continue
                    parts.append(part.type.name)
                    if part.type.name in ("Transform", "RectTransform"):
                        transform = part.read_typetree()
                p = transform["m_LocalPosition"]
                print("AST tree", os.path.basename(path), "  " * depth + node["m_Name"], "on" if node["m_IsActive"] else "off",
                      f'({p["x"]:.2f} {p["y"]:.2f} {p["z"]:.2f})', ",".join(parts[1:]))
                if depth < 7:
                    for child in transform["m_Children"]:
                        t = go.assets_file.objects.get(child["m_PathID"])
                        if t is not None:
                            show(go.assets_file.objects[t.read_typetree()["m_GameObject"]["m_PathID"]], depth + 1)

            show(obj, 0)
    except Exception as e:
        print("AST cannot read", os.path.basename(path), type(e).__name__, e)
