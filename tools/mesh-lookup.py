import glob, os, sys
import numpy as np
import UnityPy
data = glob.glob(os.path.join(sys.argv[1], "*_Data"))[0]
files = [f for f in glob.glob(os.path.join(data, "**", "*"), recursive=True) if os.path.isfile(f) and not f.endswith((".resS", ".json", ".resource"))]
def matrix(t):
    p, q, s = t["m_LocalPosition"], t["m_LocalRotation"], t["m_LocalScale"]
    x, y, z, w = q["x"], q["y"], q["z"], q["w"]
    r = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)], [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)], [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
    m = np.eye(4); m[:3, :3] = r * [s["x"], s["y"], s["z"]]; m[:3, 3] = p["x"], p["y"], p["z"]
    return m
np.set_printoptions(precision=3, suppress=True, linewidth=250)
seen = 0
def parts(go):
    f = go.assets_file
    return [f.objects.get(c["component"]["m_PathID"]) for c in go.read_typetree()["m_Component"]]
def verts(mesh_ptr):
    mesh = mesh_ptr.deref_parse_as_object()
    from UnityPy.helpers.MeshHelper import MeshHandler
    h = MeshHandler(mesh); h.process()
    return np.array(h.m_Vertices, dtype=float).reshape(-1, 3) if len(h.m_Vertices) else np.zeros((0, 3))
def down(go, at, deep):
    ps = [p for p in parts(go) if p is not None]
    t = next(p for p in ps if p.type.name == "Transform").read_typetree()
    here = at @ matrix(t) if deep else at
    name = go.peek_name()
    for p in ps:
        try:
            if "Collider" in p.type.name and p.type.name != "WheelCollider":
                n = p.read_typetree()
                print("MESH collider", name, p.type.name, "on" if n.get("m_Enabled") else "off", "trigger" if n.get("m_IsTrigger") else "", "center", n.get("m_Center"), "size", n.get("m_Size"), "at", here[:3, 3], "y axis", here[:3, 1])
            if p.type.name == "MeshFilter" and any(k in name for k in ("Drivable", "SolarPanel", "LOD0")):
                v = verts(p.parse_as_object().m_Mesh)
                w = (here[:3, :3] @ v.T).T + here[:3, 3] if len(v) else v
                print("MESH mesh", name, len(w), "min", w.min(0) if len(w) else "", "max", w.max(0) if len(w) else "")
                if len(w) and w.max(0)[1] > 1.4 and "Wire" not in name:
                    for y in sorted(set(np.round(w[w[:, 1] > 1.35][:, 1], 2)), reverse=True):
                        near = w[np.abs(w[:, 1] - y) < .0051]
                        print("MESH   y", y, "n", len(near), "x", near[:, 0].min(), near[:, 0].max(), "z", near[:, 2].min(), near[:, 2].max())
        except Exception as e:
            print("MESH cannot", name, p.type.name, type(e).__name__, e)
    for c in t["m_Children"]:
        f = go.assets_file
        down(f.objects[f.objects[c["m_PathID"]].read_typetree()["m_GameObject"]["m_PathID"]], here, deep + 1)
for path in files:
    try: env = UnityPy.load(path)
    except Exception: continue
    for o in list(env.objects):
        if o.type.name != "GameObject" or "GolfCarWreckDrivableMesh" != (o.peek_name() or ""): continue
        f = o.assets_file; go = o
        while True:
            t = next(p for p in parts(go) if p is not None and p.type.name == "Transform").read_typetree()
            up = t["m_Father"]["m_PathID"]
            if not up: break
            go = f.objects[f.objects[up].read_typetree()["m_GameObject"]["m_PathID"]]
        print("MESH in", os.path.basename(path), "top", go.peek_name())
        if seen < 2: down(go, np.eye(4), 0)
        seen += 1
print("MESH found", seen)
