#!/usr/bin/env python3
"""What the thermal view depends on, out of the files of the free dedicated server. Only names and numbers are printed ("HEAT ...").
  heat-lookup.py <server folder>
Layers and which of them cameras draw, the versions of the plain shader the game ships, its see-through materials, and how skins of characters are made."""
import collections, glob, os, sys
import UnityPy

data = glob.glob(os.path.join(sys.argv[1], "*_Data"))[0]
files = [p for p in sorted(glob.glob(os.path.join(data, "globalgamemanagers*")) + glob.glob(os.path.join(data, "level*")) + glob.glob(os.path.join(data, "*.assets")) + glob.glob(os.path.join(data, "StreamingAssets", "**", "*.bundle"), recursive=True)) if not p.endswith((".resS", ".resource"))]
env = UnityPy.load(*files)
print("HEAT files", len(files))


def dictionary(pairs):
    return {k: v for k, v in (p if isinstance(p, (tuple, list)) else (p["first"], p["second"]) for p in pairs)}


def words(node):
    if "m_ValidKeywords" in node:
        return set(node["m_ValidKeywords"])
    return set((node.get("m_ShaderKeywords") or "").split())


shaders, materials = {}, {}
for obj in env.objects:
    kind, where = obj.type.name, os.path.basename(obj.assets_file.name)
    try:
        if kind == "TagManager":
            print("HEAT layers", list(enumerate(obj.read_typetree()["layers"])))
        elif kind == "Camera":
            node = obj.read_typetree()
            go = obj.assets_file.objects[node["m_GameObject"]["m_PathID"]]
            print("HEAT camera", where, go.peek_name(), hex(node["m_CullingMask"]["m_Bits"] & 0xFFFFFFFF))
        elif kind == "Shader":
            form = obj.read_typetree()["m_ParsedForm"]
            shaders[(obj.assets_file.name.lower(), obj.path_id)] = form["m_Name"]
            if form["m_Name"] != "HDRP/Unlit":
                continue
            names = form.get("m_KeywordNames", [])
            for sub in form["m_SubShaders"]:
                for part in sub["m_Passes"]:
                    title = part["m_State"]["m_Name"]
                    for stage in ("progVertex", "progFragment"):
                        made = set()
                        prog = part[stage]
                        for group in [prog.get("m_SubPrograms", [])] + list(prog.get("m_PlayerSubPrograms", [])):
                            for one in group:
                                made.add(" ".join(sorted(names[i] for i in one.get("m_KeywordIndices", []) if i < len(names))))
                        print("HEAT shader", where, title, stage, len(made))
                        if title == "ForwardOnly":
                            for one in sorted(made)[:120]:
                                print("HEAT version", stage, one or "(none)")
        elif kind == "Material":
            node = obj.read_typetree()
            materials[(obj.assets_file.name.lower(), obj.path_id)] = node
    except Exception as e:
        print("HEAT cannot read", where, kind, type(e).__name__, str(e)[:100])


def target(holder, pointer):
    """Which file and number a pointer means."""
    if pointer["m_FileID"] == 0:
        return holder.assets_file.name.lower(), pointer["m_PathID"]
    return os.path.basename(holder.assets_file.externals[pointer["m_FileID"] - 1].path).lower(), pointer["m_PathID"]


by_holder = {(o.assets_file.name.lower(), o.path_id): o for o in env.objects if o.type.name == "Material"}
shown = 0
for key, node in materials.items():
    name = shaders.get(target(by_holder[key], node["m_Shader"]), "?")
    if name == "HDRP/Unlit" or "rainbow" in node["m_Name"].lower():
        see_through = "_SURFACE_TYPE_TRANSPARENT" in words(node)
        saved = node["m_SavedProperties"]
        floats = dictionary(saved["m_Floats"])
        if (see_through or "rainbow" in node["m_Name"].lower()) and shown < 60:
            shown += 1
            print("HEAT material", key[0], node["m_Name"], name, "queue", node.get("m_CustomRenderQueue"), sorted(words(node)), "off", node.get("disabledShaderPasses"),
                  {k: round(v, 3) for k, v in floats.items() if any(w in k for w in ("Blend", "ZTest", "ZWrite", "Cull", "Stencil", "Fog", "Alpha", "Surface", "Queue"))})

drawn = collections.Counter()
for obj in env.objects:
    if "Renderer" in obj.type.name:
        try:
            node = obj.parse_as_object()
            drawn[(obj.assets_file.objects[node.m_GameObject.m_PathID].parse_as_object().m_Layer, obj.type.name)] += 1
        except Exception as e:
            drawn[(-1, type(e).__name__)] += 1
print("HEAT renderers by layer", sorted(drawn.items()))

seen = collections.Counter()
for obj in env.objects:
    if obj.type.name != "SkinnedMeshRenderer":
        continue
    try:
        node = obj.read_typetree()
        go = obj.assets_file.objects[node["m_GameObject"]["m_PathID"]]
        body = go.read_typetree()
        looks = []
        for pointer in node["m_Materials"]:
            key = target(obj, pointer)
            material = materials.get(key)
            if material is None:
                looks.append("?")
                continue
            shader = shaders.get(target(by_holder[key], material["m_Shader"]), "?")
            kinds = words(material)
            looks.append(f"{material['m_Name']}<{shader}>{' CUT' if '_ALPHATEST_ON' in kinds else ''}{' CLEAR' if '_SURFACE_TYPE_TRANSPARENT' in kinds else ''}")
        solid = sum("Collider" in obj.assets_file.objects[c["component"]["m_PathID"]].type.name for c in body["m_Component"] if c["component"]["m_PathID"] in obj.assets_file.objects)
        seen[(body["m_Name"], body["m_Layer"], node["m_RenderingLayerMask"], solid, ", ".join(looks))] += 1
    except Exception as e:
        seen[("cannot read", 0, 0, 0, type(e).__name__)] += 1
print("HEAT skins", sum(seen.values()), "layers", collections.Counter({k[1]: 0 for k in seen}) and dict(collections.Counter(k[1] for k in seen.elements())), "with a collider", sum(1 for k in seen.elements() if k[3]))
for (name, layer, rendering, solid, looks), count in sorted(seen.items(), key=lambda e: e[0][0])[:700]:
    if "-v" in sys.argv:
        print("HEAT skin", count, name, "layer", layer, "light layers", rendering, "colliders", solid, "|", looks[:300])
