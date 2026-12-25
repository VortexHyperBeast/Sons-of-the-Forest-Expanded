// Prints the method and property signatures of a few named game types, to look up how to call them.
//   ApiDump <folder with dlls> <file with one regex per line, matched against the full type name>
// A line "names <regex>" prints only the names of the types.
using System.Text.RegularExpressions;
using Mono.Cecil;

const string NamesOnly = "names ";
var lines = File.ReadAllLines(args[1]).Select(l => l.Trim()).Where(l => l != "" && !l.StartsWith('#')).ToList();
var patterns = lines.Where(l => !l.StartsWith(NamesOnly)).Select(ToRegex).ToList();
var namePatterns = lines.Where(l => l.StartsWith(NamesOnly)).Select(l => ToRegex(l.Substring(NamesOnly.Length))).ToList();
// With what is in the list, otherwise a caller cannot be written.
static string Name(TypeReference type) => type is GenericInstanceType full ? $"{type.Name}<{string.Join(", ", full.GenericArguments.Select(Name))}>" : type.Name;
static Regex ToRegex(string line) => new("^(" + line + ")$");

foreach (var file in Directory.GetFiles(args[0], "*.dll").OrderBy(f => f))
{
    using var module = ModuleDefinition.ReadModule(file);
    foreach (var type in module.GetTypes().Where(t => !t.IsNested && namePatterns.Any(p => p.IsMatch(t.FullName))))
        Console.WriteLine($"API name {type.FullName} : {type.BaseType?.Name}  [{Path.GetFileName(file)}]");
    foreach (var type in module.GetTypes().Where(t => patterns.Any(p => p.IsMatch(t.FullName))))
    {
        Console.WriteLine($"API ## {type.FullName} : {type.BaseType?.Name}  [{Path.GetFileName(file)}]");
        if (type.IsEnum)
        {
            Console.WriteLine("API    " + string.Join(", ", type.Fields.Where(f => f.HasConstant).Select(f => $"{f.Name}={f.Constant}")));
            continue;
        }
        foreach (var f in type.Fields.Where(f => type.IsValueType && !f.Name.StartsWith("Native")))
            Console.WriteLine($"API    field {f.FieldType.Name} {f.Name}");
        foreach (var p in type.Properties)
            Console.WriteLine($"API    prop {Name(p.PropertyType)} {p.Name}");
        foreach (var m in type.Methods.Where(m => !m.IsGetter && !m.IsSetter && !(m.IsConstructor && m.IsStatic)))
            Console.WriteLine($"API    {(m.IsStatic ? "static " : "")}{Name(m.ReturnType)} {m.Name}({string.Join(", ", m.Parameters.Select(a => Name(a.ParameterType) + " " + a.Name))})");
    }
}
