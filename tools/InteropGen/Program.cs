// Makes the C# reference files a mod compiles against, the way RedLoader does on a
// player's PC at first start, but without starting the game.
//   InteropGen <GameAssembly.dll> <global-metadata.dat> <globalgamemanagers> <output folder> [file with method names]
// With a file, it also prints what those methods call (see Calls.cs).
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using AssetRipper.Primitives;
using Cpp2IL.Core;
using Cpp2IL.Core.Api;
using Cpp2IL.Core.InstructionSets;
using Cpp2IL.Core.OutputFormats;
using Cpp2IL.Core.ProcessingLayers;
using Il2CppInterop.Common;
using Il2CppInterop.Generator;
using Il2CppInterop.Generator.Runners;
using LibCpp2IL;

if (args.Length is not (4 or 5))
{
    Console.Error.WriteLine("usage: InteropGen <GameAssembly> <metadata> <globalgamemanagers> <output> [calls]");
    return 2;
}

var (gameAssembly, metadata, managers, output) = (args[0], args[1], args[2], args[3]);
var version = ReadUnityVersion(managers);
Console.WriteLine($"Unity {version}");

var unityLibs = Path.Combine(output, "unity-libs");
var gameLibs = Path.Combine(output, "Game");
Directory.CreateDirectory(unityLibs);
Directory.CreateDirectory(gameLibs);

using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
{
    var url = $"https://unity.bepinex.dev/libraries/{version.Major}.{version.Minor}.{version.Build}.zip";
    Console.WriteLine($"Downloading {url}");
    using var zip = new ZipArchive(new MemoryStream(await http.GetByteArrayAsync(url)));
    zip.ExtractToDirectory(unityLibs, true);
}

InstructionSetRegistry.RegisterInstructionSet<X86InstructionSet>(DefaultInstructionSets.X86_32);
InstructionSetRegistry.RegisterInstructionSet<X86InstructionSet>(DefaultInstructionSets.X86_64);
LibCpp2IlBinaryRegistry.RegisterBuiltInBinarySupport();
Cpp2IL.Core.Logging.Logger.ErrorLog += (message, source) => Console.WriteLine($"[{source}] {message.Trim()}");

Cpp2IlApi.InitializeLibCpp2Il(gameAssembly, metadata, version, false);
if (args.Length == 5)
{
    Calls.Print(Cpp2IlApi.CurrentAppContext, File.ReadAllLines(args[4])
        .Where(l => l.Trim() != "" && !l.StartsWith('#')).Select(l => new Regex($"^({l.Trim()})$")).ToList());
}

var layers = new List<Cpp2IlProcessingLayer> { new AttributeInjectorProcessingLayer() };
foreach (var layer in layers) layer.PreProcess(Cpp2IlApi.CurrentAppContext, layers);
foreach (var layer in layers) layer.Process(Cpp2IlApi.CurrentAppContext);
var assemblies = new AsmResolverDllOutputFormatDefault().BuildAssemblies(Cpp2IlApi.CurrentAppContext);
Console.WriteLine($"Cpp2IL made {assemblies.Count} assemblies");

Il2CppInteropGenerator.Create(new GeneratorOptions
{
    GameAssemblyPath = gameAssembly,
    Source = assemblies,
    OutputDir = gameLibs,
    UnityBaseLibsDir = unityLibs,
}).AddInteropAssemblyGenerator().Run();

var count = Directory.GetFiles(gameLibs, "*.dll").Length;
Console.WriteLine($"Il2CppInterop wrote {count} files");
return count > 50 ? 0 : 1;

// The version is a zero-terminated text at 0x14 or 0x30, depending on the Unity version.
static UnityVersion ReadUnityVersion(string file)
{
    using var stream = File.OpenRead(file);
    foreach (var offset in new[] { 0x14, 0x30 })
    {
        stream.Position = offset;
        var text = new StringBuilder();
        int b;
        while ((b = stream.ReadByte()) > 0 && text.Length < 32) text.Append((char)b);
        if (text.Length > 5 && char.IsDigit(text[0]) && text.ToString().Contains('.'))
            return UnityVersion.Parse(text.ToString());
    }
    throw new InvalidDataException("Unity version not found in " + file);
}
