#!/usr/bin/env python3
"""Checks with the free dedicated server that the faces and the jacket of the players fit onto one skeleton, the way Game/Face.cs
of Expanded Menus puts them together. Prints only numbers and names of bones ("FACE ...").
  faces-lookup.py <server folder>"""
import glob, os, re, sys
import numpy as np
import UnityPy

files = glob.glob(os.path.join(sys.argv[1], "*_Data", "StreamingAssets", "**", "*.bundle"), recursive=True)
env = UnityPy.load(*files)
WANTED = ["WhiteHead", "BlackHead", "LatinHead", "AsianHead", "BlackHeadA", "WhiteAHead", "BlackBHead", "LatinAHead", "TacticalJacket"]


def matrix(t):
    p, q, s = t["m_LocalPosition"], t["m_LocalRotation"], t["m_LocalScale"]
    x, y, z, w = q["x"], q["y"], q["z"], q["w"]
    r = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
    m = np.eye(4)
    m[:3, :3] = r * [s["x"], s["y"], s["z"]]
    m[:3, 3] = p["x"], p["y"], p["z"]
    return m


def parts_of(go):
    """All skinned meshes below an object with their matrix to its top, the bind poses and the paths of the bones."""
    file, found = go.assets_file, []

    def down(one, to_top):
        node = one.read_typetree()
        parts = [file.objects.get(c["component"]["m_PathID"]) for c in node["m_Component"]]
        t = next(p for p in parts if p.type.name == "Transform").read_typetree()
        here = to_top @ matrix(t)
        for p in parts:
            if p is not None and p.type.name == "SkinnedMeshRenderer":
                skin = p.parse_as_object()
                raw = next(q for q in parts if q.type.name == "MonoBehaviour").get_raw_data()
                paths = [m.decode() for m in re.findall(rb"Hips[A-Za-z0-9_/]*", raw)]
                mesh = skin.m_Mesh.deref_parse_as_object()
                binds = [np.array([[getattr(b, f"e{r}{c}") for c in range(4)] for r in range(4)]) for b in mesh.m_BindPose]
                found.append((node["m_Name"], here, binds, paths[1:], skin, mesh))
        for child in t["m_Children"]:
            down(file.objects[file.objects[child["m_PathID"]].read_typetree()["m_GameObject"]["m_PathID"]], here)

    down(go, np.eye(4))
    return found


reference = None
tops = {}
for obj in env.objects:
    if obj.type.name == "GameObject":
        name = obj.peek_name()
        if name in WANTED:
            t = next(obj.assets_file.objects[c["component"]["m_PathID"]] for c in obj.read_typetree()["m_Component"])
            if t.read_typetree()["m_Father"]["m_PathID"] == 0 and parts_of(obj):
                tops[name] = obj
print("FACE found", sorted(tops))
world = {}
np.set_printoptions(precision=3, suppress=True)
for name in ["TacticalJacket"] + WANTED[:-1]:
    if name not in tops:
        continue
    bones = dict(world)
    try:
        for part, node, binds, paths, skin, mesh in sorted(parts_of(tops[name]), key=lambda p: -len(p[2])):
            print("FACE", name, part, "node", node[:3, 3], "binds", len(binds), "paths", len(paths), "bones", len(skin.m_Bones), "materials", len(skin.m_Materials), "submeshes", len(mesh.m_SubMeshes), "vertices", mesh.m_VertexData.m_VertexCount if mesh.m_VertexData else None, "blends", [round(w, 1) for w in skin.m_BlendShapeWeights if w])
            if "eye" in part.lower() or len(binds) < 6:
                for ref in skin.m_Materials:
                    try:
                        mat = ref.deref_parse_as_object()
                        try:
                            shader = mat.m_Shader.deref_parse_as_object().m_ParsedForm.m_Name
                        except Exception as e:
                            shader = f"? {type(e).__name__}"
                        saved = mat.m_SavedProperties
                        print("FACE   material", mat.m_Name, "|", shader, "|", mat.m_ShaderKeywords if hasattr(mat, "m_ShaderKeywords") else getattr(mat, "m_ValidKeywords", None))
                        print("FACE     floats", {k: round(v, 3) for k, v in saved.m_Floats if v})
                        print("FACE     colors", {k: (round(c.r, 2), round(c.g, 2), round(c.b, 2), round(c.a, 2)) for k, c in saved.m_Colors})
                        print("FACE     textures", [k for k, t in saved.m_TexEnvs if t.m_Texture.m_PathID])
                    except Exception as e:
                        print("FACE   material not read", type(e).__name__, e)
            if len(binds) != len(paths):
                print("FACE   paths", paths)
                continue
            shared = [(p, bones[p] @ b) for p, b in zip(paths, binds) if p in bones]
            if shared:
                offset = shared[0][1]
                print("FACE   shared", len(shared), "worst", max(float(np.abs(s - offset).max()) for _, s in shared), "offset", offset[:3].tolist() if np.abs(offset - np.eye(4)).max() > 0.001 else "none", "node differs by", float(np.abs(offset - node).max()))
            else:
                def off(to):
                    lids = [(to @ np.linalg.inv(b), next((m for q, m in bones.items() if q.startswith(p.replace("Eye_", "EyelidUp1_").rsplit("_", 1)[0] + "_")), None)) for p, b in zip(paths, binds) if "Eye_" in p]
                    return max([float(np.linalg.norm(m[:3, 3] - lid[:3, 3])) for m, lid in lids if lid is not None], default=9)
                offset = min((np.eye(4), node), key=off) if bones else np.eye(4)
                print("FACE   eyes off by", off(offset))
                print("FACE   nothing shared, node", node[:3].round(3).tolist())
            for p, b in zip(paths, binds):
                if p not in bones:
                    bones[p] = offset @ np.linalg.inv(b)
        if not world:
            world = dict(bones)
        for p, m in bones.items():
            last = p.rsplit("/", 1)[-1]
            if name in ("TacticalJacket", "WhiteHead", "BlackBHead") and "Finger" not in p and "Hand" not in last or "Eye" in last or last == "Head1":
                print("FACE   bone", name, last, m[:3, 3], "scale", np.linalg.norm(m[:3, :3], axis=0))
    except Exception as e:
        print("FACE cannot read", name, type(e).__name__, e)
