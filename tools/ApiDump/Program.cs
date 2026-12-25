// Prints the method and property signatures of a few named game types, to look up how to call them.
//   ApiDump <folder with dlls> <file with one regex per line, matched against the full type name>
using System.Text.RegularExpressions;
using Mono.Cecil;

var patterns = File.ReadAllLines(args[1]).Where(l => l.Trim() != "" && !l.StartsWith('#'))
    .Select(l => new Regex("^(" + l.Trim() + ")$")).ToList();

foreach (var file in Directory.GetFiles(args[0], "*.dll").OrderBy(f => f))
{
    using var module = ModuleDefinition.ReadModule(file);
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
            Console.WriteLine($"API    prop {p.PropertyType.Name} {p.Name}");
        foreach (var m in type.Methods.Where(m => !m.IsGetter && !m.IsSetter && !m.IsConstructor))
            Console.WriteLine($"API    {(m.IsStatic ? "static " : "")}{m.ReturnType.Name} {m.Name}({string.Join(", ", m.Parameters.Select(a => a.ParameterType.Name + " " + a.Name))})");
    }
}
