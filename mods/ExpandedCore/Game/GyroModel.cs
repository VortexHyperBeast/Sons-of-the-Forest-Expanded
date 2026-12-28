using UnityEngine;
using Object = UnityEngine.Object;

namespace ExpandedCore;

/// <summary>One gyrocopter that can be seen: the finished one, or a building site with an outline of what is missing.</summary>
internal sealed class GyroModel
{
    private const float FastestTurn = 1300f; // Degrees a second. Faster looks like standing still on a screen.

    private static readonly Dictionary<GyroPaint, Material> Paints = new();
    private static readonly Dictionary<(GyroPiece, GyroPaint), Mesh> Whole = new();
    private static Material _outline, _forbidden;

    private readonly GameObject _root;
    private readonly Transform _rotor, _propeller;
    private readonly List<GameObject> _shown = new();
    private readonly List<Mesh> _own = new();
    private readonly List<Collider> _solid = new();
    private MeshRenderer[] _outlines = Array.Empty<MeshRenderer>();
    private bool _isSolid;
    private Vector3 _at = new(float.MaxValue, 0f, 0f);
    private Quaternion _turn;
    private float _progress = -1f;
    private float _angle;

    public GyroModel(string name)
    {
        _root = new GameObject(name);
        _rotor = Child("Rotor", GyroShape.RotorHub.ToUnity());
        _propeller = Child("Propeller", GyroShape.PropellerHub.ToUnity());
        AddBox(new Vector3(0f, 0.62f, -0.05f), new Vector3(2.2f, 0.6f, 2.9f));
        AddBox(new Vector3(0f, 1.5f, -0.75f), new Vector3(0.7f, 1.4f, 1f));
        AddBox(new Vector3(0f, 1.4f, -2.9f), new Vector3(1.6f, 0.9f, 0.7f));
        SetSolidNow(false);
    }

    public Transform Transform => _root.transform;

    /// <summary>Players and creatures bump into it. Off while it moves, otherwise it would bump into itself.</summary>
    public bool Solid
    {
        set
        {
            if (value != _isSolid)
                SetSolidNow(value);
        }
    }

    public void SetSolidNow(bool solid)
    {
        _isSolid = solid;
        foreach (var box in _solid)
            box.enabled = solid;
    }

    public void Place(Vector3 position, Quaternion turn)
    {
        // Most of them just stand there.
        if (position == _at && turn == _turn)
            return;
        (_at, _turn) = (position, turn);
        _root.transform.SetPositionAndRotation(position, turn);
    }

    public void Spin(float rotor, float power, float seconds)
    {
        if (rotor < 0.01f && power < 0.01f)
            return;
        _angle = (_angle + rotor * FastestTurn * seconds) % 360f;
        _rotor.localRotation = Quaternion.Euler(0f, _angle, 0f);
        _propeller.Rotate(0f, 0f, (power > 0f ? 0.35f + power : 0f) * FastestTurn * seconds);
    }

    /// <param name="progress">0 to 1. At 1 it is finished.</param>
    public void Build(float progress)
    {
        if (Mathf.Approximately(progress, _progress))
            return;
        _progress = progress;
        Clear();
        foreach (var piece in Enum.GetValues<GyroPiece>())
        {
            var parent = piece switch { GyroPiece.Rotor => _rotor, GyroPiece.Propeller => _propeller, _ => _root.transform };
            foreach (var paint in Enum.GetValues<GyroPaint>())
            {
                if (progress >= 1f)
                    Show(parent, WholeMesh(piece, paint), Paint(paint));
                else if (progress > 0f)
                    Show(parent, Own(ToMesh(GyroShape.Join(piece, paint, 0f, progress))), Paint(paint));
            }

            if (progress < 1f)
                Show(parent, Own(ToLines(GyroShape.Join(piece, null, progress, 1f))), Outline);
        }

        _outlines = progress > 0f ? Array.Empty<MeshRenderer>() : _root.GetComponentsInChildren<MeshRenderer>();
    }

    /// <summary>For the outline that is still being placed.</summary>
    public void Allow(bool allowed)
    {
        foreach (var line in _outlines)
            line.sharedMaterial = allowed ? Outline : Forbidden;
    }

    public void Show(bool shown)
    {
        if (_root.activeSelf != shown)
            _root.SetActive(shown);
    }

    public void Destroy()
    {
        Clear();
        if (_root != null)
            Object.Destroy(_root);
    }

    /// <summary>The meshes and materials that all of them share.</summary>
    public static void Warm()
    {
        foreach (var paint in Enum.GetValues<GyroPaint>())
        {
            Paint(paint);
            foreach (var piece in Enum.GetValues<GyroPiece>())
                WholeMesh(piece, paint);
        }

        _ = (Outline, Forbidden);
    }

    private void Clear()
    {
        foreach (var part in _shown.Where(p => p != null))
        {
            // Destroyed only at the end of the frame.
            part.SetActive(false);
            Object.Destroy(part);
        }

        foreach (var mesh in _own.Where(m => m != null))
            Object.Destroy(mesh);
        _shown.Clear();
        _own.Clear();
    }

    private Transform Child(string name, Vector3 at)
    {
        var child = new GameObject(name).transform;
        child.SetParent(_root.transform, false);
        child.localPosition = at;
        return child;
    }

    private void AddBox(Vector3 middle, Vector3 size)
    {
        var box = _root.AddComponent<BoxCollider>();
        (box.center, box.size) = (middle, size);
        _solid.Add(box);
    }

    private void Show(Transform parent, Mesh mesh, Material material)
    {
        if (mesh == null || mesh.vertexCount == 0)
            return;
        var part = new GameObject("Part");
        part.transform.SetParent(parent, false);
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        part.AddComponent<MeshRenderer>().sharedMaterial = material;
        _shown.Add(part);
    }

    private Mesh Own(Mesh mesh)
    {
        _own.Add(mesh);
        return mesh;
    }

    private static Mesh WholeMesh(GyroPiece piece, GyroPaint paint)
    {
        if (!Whole.TryGetValue((piece, paint), out var mesh) || mesh == null)
        {
            Whole[(piece, paint)] = mesh = ToMesh(GyroShape.Join(piece, paint, 0f, 1f));
            mesh.hideFlags = HideFlags.DontUnloadUnusedAsset;
        }

        return mesh;
    }

    private static Mesh ToMesh(ShapeMesh shape)
    {
        var mesh = new Mesh();
        mesh.vertices = shape.Points.Select(p => p.ToUnity()).ToArray();
        mesh.normals = shape.Normals.Select(n => n.ToUnity()).ToArray();
        mesh.triangles = shape.Triangles.ToArray();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh ToLines(ShapeMesh shape)
    {
        var mesh = new Mesh();
        mesh.vertices = shape.Edges.Select(p => p.ToUnity()).ToArray();
        mesh.SetIndices(Enumerable.Range(0, shape.Edges.Count).ToArray(), MeshTopology.Lines, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Material Paint(GyroPaint paint)
    {
        if (Paints.TryGetValue(paint, out var material) && material != null)
            return material;
        var (color, metallic, smoothness) = paint switch
        {
            GyroPaint.Metal => (new Color(0.32f, 0.32f, 0.33f), 0.8f, 0.45f),
            GyroPaint.Wood => (new Color(0.25f, 0.16f, 0.09f), 0f, 0.15f),
            GyroPaint.Rope => (new Color(0.45f, 0.36f, 0.22f), 0f, 0.05f),
            GyroPaint.Tarp => (new Color(0.05f, 0.11f, 0.16f), 0f, 0.4f),
            GyroPaint.Rubber => (new Color(0.03f, 0.03f, 0.03f), 0f, 0.25f),
            GyroPaint.Tape => (new Color(0.38f, 0.38f, 0.4f), 0.1f, 0.5f),
            _ => (new Color(0.55f, 0.25f, 0.12f), 0.9f, 0.55f),
        };
        material = Make("HDRP/Lit", color);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        return Paints[paint] = material;
    }

    private static Material Outline => _outline != null ? _outline : _outline = Make("HDRP/Unlit", new Color(0.55f, 0.8f, 1f));
    private static Material Forbidden => _forbidden != null ? _forbidden : _forbidden = Make("HDRP/Unlit", new Color(1f, 0.2f, 0.1f));

    private static Material Make(string shaderName, Color color)
    {
        var shader = Shader.Find(shaderName);
        if (shader == null)
            CoreLog.Info($"gyrocopter: the game has no shader {shaderName}");
        var material = new Material(shader != null ? shader : Shader.Find("HDRP/Lit")) { hideFlags = HideFlags.DontUnloadUnusedAsset };
        material.SetColor("_BaseColor", color);
        material.SetColor("_UnlitColor", color);
        return material;
    }

    /// <summary>One flat sheet with a picture on both sides, for the blueprint.</summary>
    public static GameObject Sheet(Texture2D picture, float width, float height)
    {
        // The book shows only this part of a page's square picture.
        const float left = 0.05f, right = 0.65f;
        var (x, z) = (width / 2f, height / 2f);
        var mesh = new Mesh();
        var corners = new[] { new Vector3(-x, 0f, -z), new Vector3(-x, 0f, z), new Vector3(x, 0f, z), new Vector3(x, 0f, -z) };
        mesh.vertices = corners.Concat(corners).ToArray();
        mesh.normals = Enumerable.Repeat(Vector3.up, 4).Concat(Enumerable.Repeat(Vector3.down, 4)).ToArray();
        mesh.uv = Enumerable.Repeat(new[] { new Vector2(left, 0f), new Vector2(left, 1f), new Vector2(right, 1f), new Vector2(right, 0f) }, 2).SelectMany(uv => uv).ToArray();
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 6, 5, 4, 7, 6, 4 };
        mesh.RecalculateBounds();
        var material = Make("HDRP/Lit", Color.white);
        material.SetTexture("_BaseColorMap", picture);
        material.SetFloat("_Smoothness", 0.1f);
        var sheet = new GameObject("ExpandedGyroBlueprint");
        sheet.AddComponent<MeshFilter>().sharedMesh = mesh;
        sheet.AddComponent<MeshRenderer>().sharedMaterial = material;
        return sheet;
    }
}
