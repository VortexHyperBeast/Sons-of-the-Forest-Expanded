#!/usr/bin/env python3
"""Prints names out of the game's files (free dedicated server), nothing is kept: animations with a word in their name and the bones of a character.
  names-lookup.py <server folder> <regex for names> <regex for the characters whose bones to print>"""
import glob, os, re, sys
import UnityPy

root, want, bodies = sys.argv[1], re.compile(sys.argv[2], re.I), re.compile(sys.argv[3], re.I)
data = glob.glob(os.path.join(root, "*_Data"))[0]
files = [f for f in glob.glob(os.path.join(data, "*.assets"))] + glob.glob(os.path.join(data, "globalgamemanagers"))
bundles = glob.glob(os.path.join(data, "StreamingAssets", "**", "*.bundle"), recursive=True)
print("NAMES files", len(files), "bundles", len(bundles))


def look(env, where):
    kinds = {}
    for obj in env.objects:
        kinds[obj.type.name] = kinds.get(obj.type.name, 0) + 1
        try:
            if obj.type.name in ("AnimationClip", "MonoBehaviour", "GameObject", "AudioClip", "Mesh", "Avatar"):
                name = obj.peek_name() or ""
                if want.search(name):
                    print("NAMES", where, obj.type.name, name)
            elif obj.type.name == "Material" and bodies.search(obj.peek_name() or ""):
                tree = obj.read_typetree()
                shader = tree["m_Shader"]
                print("NAMES material", tree["m_Name"], "shader", shader["m_FileID"], shader["m_PathID"], "keywords", tree.get("m_ValidKeywords"), "queue", tree.get("m_CustomRenderQueue"))
                print("NAMES   textures", [k for k, v in tree["m_SavedProperties"]["m_TexEnvs"] if v["m_Texture"]["m_PathID"]], "floats", {k: round(v, 3) for k, v in tree["m_SavedProperties"]["m_Floats"] if re.search("Alpha|Double|Smooth|Metal|Cull|Surface|Normal|Fur|Blood|Snow|Wet", k)})
                print("NAMES   colors", [k for k, v in tree["m_SavedProperties"]["m_Colors"]])
            elif obj.type.name == "AnimatorController":
                tree = obj.read_typetree()
                texts = [t[1] if isinstance(t, (list, tuple)) else t for t in tree.get("m_TOS", [])]
                hits = sorted({t for t in texts if want.search(t)})
                if hits or bodies.search(tree["m_Name"]):
                    print("NAMES controller", tree["m_Name"], len(texts), hits[:40])
                    if bodies.search(tree["m_Name"]):
                        print("NAMES   all", sorted(set(texts))[:400])
            if obj.type.name == "Avatar" and bodies.search(obj.peek_name() or ""):
                tree = obj.read_typetree()
                paths = [t[1] if isinstance(t, (list, tuple)) else t for t in tree["m_TOS"]]
                print("NAMES bones of", tree["m_Name"], len(paths))
                skeleton = tree["m_Avatar"]["m_AvatarSkeleton"]["data"]
                pose = tree["m_Avatar"]["m_AvatarSkeletonPose"]["data"]["m_X"]
                lookup = {(t[0] if isinstance(t, (list, tuple)) else 0): (t[1] if isinstance(t, (list, tuple)) else t) for t in tree["m_TOS"]}
                for i, (node, x) in enumerate(zip(skeleton["m_Node"], pose)):
                    path = lookup.get(skeleton["m_ID"][i], "?")
                    print(f"NAMES   {i} <{node['m_ParentId']} {path.split('/')[-1]} t {[round(x['t'][k], 3) for k in 'xyz']} q {[round(x['q'][k], 3) for k in 'xyzw']} s {round(x['s']['x'], 2)}")
        except Exception as e:
            print("NAMES error", where, obj.type.name, type(e).__name__, str(e)[:80])
    return kinds


print("NAMES kinds", look(UnityPy.load(*files), "main"))
for bundle in bundles:
    if os.path.getsize(bundle) < 400_000_000:
        look(UnityPy.load(bundle), os.path.basename(bundle)[:40])
