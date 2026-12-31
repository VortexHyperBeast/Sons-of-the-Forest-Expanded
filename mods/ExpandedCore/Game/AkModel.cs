using Endnight.Environment;
using Endnight.Utilities;
using FMODCustom;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SonsSdk;
using UnityEngine;

namespace ExpandedCore;

/// <summary>
/// How the AK-74 looks and sounds: "FPS AK-74m animations" by Cransh, its rifle by creationwasteland (both CC BY, THIRD-PARTY-NOTICES.md),
/// made smaller by <c>tools/ak/make.py</c>.
/// </summary>
internal static class AkModel
{
    public const string Out = "ak-out", In = "ak-in", Bolt = "ak-bolt", Dry = "ak-dry";
    private const float HeardWithin = 25f, HeardFull = 1.5f;
    private static readonly string[] Sounds = { Out, In, Bolt, Dry };
    private static readonly string[] Names = { "Body", "Bolt", "Trigger", "Safety", "Magazine", "Spare" };

    private static string _folder;
    private static Task<AkShape> _reads;
    private static Mesh[] _meshes;
    private static Material _steel;
    private static string _mute;

    public static bool Ready => _steel != null && _meshes != null;
    public static AkShape Shape { get; private set; }

    /// <summary>At the start of the mod: nobody has to wait for the reading.</summary>
    public static void Read(string folder)
    {
        _folder = Path.Combine(folder, "sounds");
        _reads ??= Task.Run(() =>
        {
            using var file = Open("ak.bin");
            var shape = AkShape.Read(file);
            try
            {
                Directory.CreateDirectory(_folder);
                foreach (var name in Sounds)
                    File.WriteAllBytes(Path.Combine(_folder, name + ".wav"), Bytes(name + ".wav"));
            }
            catch (Exception e)
            {
                _mute = $"not written: {e.Message}";
            }

            return shape;
        });
    }

    /// <summary>On the loading screen, where long frames do not matter.</summary>
    public static void Load()
    {
        if (Ready || _reads == null)
            return;
        Shape = _reads.GetAwaiter().GetResult();
        _meshes = Shape.Parts.Select(Make).ToArray();
        _steel = Keep(new Material(Shader.Find("HDRP/Lit")) { name = "Expanded AK-74" });
        _steel.SetTexture("_BaseColorMap", Picture("ak-colour.jpg", false));
        _steel.SetTexture("_NormalMap", Picture("ak-bumps.jpg", true));
        _steel.SetTexture("_MaskMap", Picture("ak-mask.png", true));
        _steel.SetColor("_BaseColor", Color.white);
        _steel.SetFloat("_NormalScale", 1f);
        _steel.SetFloat("_Metallic", 1f);
        _steel.EnableKeyword("_NORMALMAP");
        _steel.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
        _steel.EnableKeyword("_MASKMAP");
        RegisterSounds();
        CoreLog.Info($"ak: model with {_meshes.Sum(m => m.vertexCount)} points, {Shape.Clips.Count} animations, shader {_steel.shader?.name}, sounds {_mute ?? "ready"}");
    }

    /// <summary>The whole rifle. Its parts are children in the order of <see cref="AkPose"/>: body, bolt, trigger, safety, magazine, second magazine.</summary>
    public static GameObject Whole(int layer, bool withSpare)
    {
        var whole = new GameObject("ExpandedAk") { layer = layer };
        for (var i = 0; i < Names.Length; i++)
        {
            if (i == AkPose.Spare && !withSpare)
                continue;
            var part = new GameObject(Names[i]) { layer = layer };
            part.transform.SetParent(whole.transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = _meshes[Math.Min(i, AkPose.Magazine)];
            part.AddComponent<MeshRenderer>().sharedMaterial = _steel;
            if (i == AkPose.Spare)
                part.SetActive(false);
        }

        return whole;
    }

    /// <summary>Lying on its side, with its middle where the thing itself is.</summary>
    public static GameObject Lying(int layer)
    {
        var lying = new GameObject("ExpandedAkLying") { layer = layer };
        var rifle = Whole(layer, false);
        rifle.transform.SetParent(lying.transform, false);
        rifle.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
        rifle.transform.localPosition = new Vector3(0.05f, 0.045f, -0.18f);
        return lying;
    }

    public static void Play(string sound, Vector3 place)
    {
        if (_mute != null)
            return;
        try
        {
            var channel = SoundTools.PlaySound(SoundTools.GetSound(sound), Audio3dAttributes.FromPosition(place), MODE._3D_WORLDRELATIVE | MODE._3D_LINEARSQUAREROLLOFF, HeardWithin, 0.55f, UnityEngine.Random.Range(0.96f, 1.04f));
            channel.set3DMinMaxDistance(HeardFull, HeardWithin);
        }
        catch (Exception e)
        {
            Mute(e.Message);
        }
    }

    public static string Mutes => _mute;

    private static void RegisterSounds()
    {
        if (_mute != null)
            return;
        try
        {
            foreach (var name in Sounds)
            {
                var sound = SoundTools.RegisterSound(name, Path.Combine(_folder, name + ".wav"), true);
                sound.getMode(out var mode);
                if (!mode.HasFlag(MODE._3D))
                    Mute($"{name} was not loaded");
            }
        }
        catch (Exception e)
        {
            Mute(e.Message);
        }
    }

    /// <summary>A rifle that reloads without a sound still is a rifle.</summary>
    private static void Mute(string why)
    {
        if (_mute != null)
            return;
        _mute = why;
        CoreLog.Fail($"ak: no sounds of the magazine, {why}");
    }

    private static Stream Open(string name) => typeof(AkModel).Assembly.GetManifestResourceStream($"Ak.{name}") ?? throw new FileNotFoundException(name);

    private static byte[] Bytes(string name)
    {
        using var file = Open(name);
        using var memory = new MemoryStream();
        file.CopyTo(memory);
        return memory.ToArray();
    }

    private static T Keep<T>(T thing) where T : UnityEngine.Object
    {
        thing.hideFlags = HideFlags.HideAndDontSave;
        return thing;
    }

    private static Texture2D Picture(string name, bool numbers)
    {
        var picture = Keep(new Texture2D(2, 2, TextureFormat.RGBA32, true, numbers));
        if (!ImageConversion.LoadImage(picture, new Il2CppStructArray<byte>(Bytes(name)), true))
            throw new InvalidDataException(name);
        picture.anisoLevel = 8;
        return picture;
    }

    private static Mesh Make(AkMesh from)
    {
        var mesh = Keep(new Mesh { name = "Expanded AK-74" });
        var (points, normals, tangents, uv) = (new Vector3[from.Count], new Vector3[from.Count], new Vector4[from.Count], new Vector2[from.Count]);
        for (var i = 0; i < from.Count; i++)
        {
            points[i] = new Vector3(from.Points[i * 3], from.Points[i * 3 + 1], from.Points[i * 3 + 2]);
            normals[i] = new Vector3(from.Normals[i * 3], from.Normals[i * 3 + 1], from.Normals[i * 3 + 2]).normalized;
            var tangent = new Vector3(from.Tangents[i * 4], from.Tangents[i * 4 + 1], from.Tangents[i * 4 + 2]).normalized;
            tangents[i] = new Vector4(tangent.x, tangent.y, tangent.z, from.Tangents[i * 4 + 3] < 0f ? -1f : 1f);
            uv[i] = new Vector2(from.Uv[i * 2], from.Uv[i * 2 + 1]);
        }

        mesh.SetVertices(new Il2CppStructArray<Vector3>(points));
        mesh.SetNormals(new Il2CppStructArray<Vector3>(normals));
        mesh.SetTangents(new Il2CppStructArray<Vector4>(tangents));
        mesh.SetUVs(0, new Il2CppStructArray<Vector2>(uv));
        mesh.SetTriangles(new Il2CppStructArray<int>(from.Triangles), 0);
        mesh.RecalculateBounds();
        return mesh;
    }
}
