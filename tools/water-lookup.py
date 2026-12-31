import glob, os, sys
import UnityPy
def turn(q, v):
    x, y, z, w = q
    t = (2 * (y * v[2] - z * v[1]), 2 * (z * v[0] - x * v[2]), 2 * (x * v[1] - y * v[0]))
    return (v[0] + w * t[0] + y * t[2] - z * t[1], v[1] + w * t[1] + z * t[0] - x * t[2], v[2] + w * t[2] + x * t[1] - y * t[0])
def world(chain, v, place=True):
    for n in chain:
        s, q, p = n["m_LocalScale"], n["m_LocalRotation"], n["m_LocalPosition"]
        if place: v = (v[0] * s["x"], v[1] * s["y"], v[2] * s["z"])
        v = turn((q["x"], q["y"], q["z"], q["w"]), v)
        if place: v = (v[0] + p["x"], v[1] + p["y"], v[2] + p["z"])
    return v
path = glob.glob(os.path.join(sys.argv[1], "*_Data", "level13"))[0]
env = UnityPy.load(path)
seen = {}
for obj in env.objects:
    if obj.type.name != "BoxCollider": continue
    node = obj.read_typetree()
    o = obj.assets_file.objects
    go = o[node["m_GameObject"]["m_PathID"]].read_typetree()
    if go["m_Layer"] != 4: continue
    parts = [o[c["component"]["m_PathID"]] for c in go["m_Component"]]
    chain, at = [], next(p for p in parts if p.type.name == "Transform")
    while True:
        n = at.read_typetree(); chain.append(n)
        if n["m_Father"]["m_PathID"] == 0: break
        at = o[n["m_Father"]["m_PathID"]]
    c, s = node["m_Center"], node["m_Size"]
    mid = world(chain, (c["x"], c["y"], c["z"])); top = world(chain, (c["x"], c["y"] + s["y"] / 2, c["z"])); up = world(chain, (0, 1, 0), False); fwd = world(chain, (0, 0, 1), False)
    key = go["m_Name"].split("Collider")[0]
    if key not in seen:
        seen[key] = 1
        names = []
        for p in parts:
            try: names.append(p.parse_monobehaviour_head().m_Script.deref_parse_as_object().m_ClassName if p.type.name == "MonoBehaviour" else p.type.name)
            except Exception as e: names.append(str(e)[:40])
        print("AST parts", key, names, "trigger", node["m_IsTrigger"], "enabled", node["m_Enabled"], "active", go["m_IsActive"], "scales", [tuple(round(n["m_LocalScale"][k], 2) for k in "xyz") for n in chain])
    f = lambda v, d=1: " ".join(f"{i:.{d}f}" for i in v)
    print("AST box", go["m_Name"].replace(" ", "_"), "top", f(top, 2), "up", f(up, 4), "fwd", f(fwd, 3), "size", f((s["x"], s["y"], s["z"])))
