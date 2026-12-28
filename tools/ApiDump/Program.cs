// Prints the method and property signatures of a few named game types, to look up how to call them.
//   ApiDump <folder with dlls> <file with one regex per line, matched against the full type name>
// A line "names <regex>" prints only the names of the types.
// A line "members <regex>" prints every "Type.Member" whose method or property name matches.
using System.Text.RegularExpressions;
using Mono.Cecil;

const string NamesOnly = "names ";
var lines = File.ReadAllLines(args[1]).Select(l => l.Trim()).Where(l => l != "" && !l.StartsWith('#')).ToList();
const string MembersOnly = "members ";
var patterns = lines.Where(l => !l.StartsWith(NamesOnly) && !l.StartsWith(MembersOnly)).Select(ToRegex).ToList();
var memberPatterns = lines.Where(l => l.StartsWith(MembersOnly)).Select(l => ToRegex(l.Substring(MembersOnly.Length))).ToList();
var namePatterns = lines.Where(l => l.StartsWith(NamesOnly)).Select(l => ToRegex(l.Substring(NamesOnly.Length))).ToList();
// With what is in the list, otherwise a caller cannot be written.
static string Name(TypeReference type) => type is GenericInstanceType full ? $"{type.Name}<{string.Join(", ", full.GenericArguments.Select(Name))}>" : type.Name;
static Regex ToRegex(string line) => new("^(" + line + ")$");

foreach (var file in Directory.GetFiles(args[0], "*.dll").OrderBy(f => f))
{
    ModuleDefinition module;
    try
    {
        module = ModuleDefinition.ReadModule(file);
    }
    catch (BadImageFormatException)
    {
        continue; // Not a .NET file.
    }

    foreach (var type in module.GetTypes().Where(t => !t.IsNested && namePatterns.Any(p => p.IsMatch(t.FullName))))
        Console.WriteLine($"API name {type.FullName} : {type.BaseType?.Name}  [{Path.GetFileName(file)}]");
    foreach (var type in module.GetTypes())
    foreach (var name in type.Properties.Select(p => p.Name).Concat(type.Methods.Where(m => !m.IsGetter && !m.IsSetter).Select(m => m.Name))
                 .Where(n => memberPatterns.Any(p => p.IsMatch(n))).Distinct())
        Console.WriteLine($"API member {type.FullName}.{name}");
    foreach (var type in module.GetTypes().Where(t => patterns.Any(p => p.IsMatch(t.FullName))))
    {
        Console.WriteLine($"API ## {type.FullName} : {type.BaseType?.Name}  [{Path.GetFileName(file)}]");
        if (type.IsEnum)
        {
            Console.WriteLine("API    " + string.Join(", ", type.Fields.Where(f => f.HasConstant).Select(f => $"{f.Name}={f.Constant}")));
            continue;
        }
        if (type.Fields.Any(f => f.HasConstant))
            Console.WriteLine("API    " + string.Join(", ", type.Fields.Where(f => f.HasConstant).Select(f => $"{f.Name}={f.Constant}")));
        foreach (var f in type.Fields.Where(f => type.IsValueType && !f.Name.StartsWith("Native")))
            Console.WriteLine($"API    field {f.FieldType.Name} {f.Name}");
        foreach (var p in type.Properties)
            Console.WriteLine($"API    prop {Name(p.PropertyType)} {p.Name}");
        foreach (var m in type.Methods.Where(m => !m.IsGetter && !m.IsSetter && !(m.IsConstructor && m.IsStatic)))
            Console.WriteLine($"API    {(m.IsStatic ? "static " : "")}{Name(m.ReturnType)} {m.Name}({string.Join(", ", m.Parameters.Select(a => Name(a.ParameterType) + " " + a.Name))})");
    }
}
