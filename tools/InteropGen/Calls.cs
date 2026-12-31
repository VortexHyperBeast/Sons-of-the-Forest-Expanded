using System.Text.RegularExpressions;
using Cpp2IL.Core.Model.Contexts;
using Iced.Intel;
using LibCpp2IL;

/// <summary>
/// Prints which game methods and texts a few named methods use, in the order of the code,
/// to look up what a menu button or a debug command really does. Names only, never the code.
/// </summary>
internal static class Calls
{
    private const int MaxLines = 80;
    private const string CallersOf = "callers ";
    private const string TypesWith = "implements ";
    private const string FieldsOf = "fields ";
    private const int VirtualTable = 0x138; // Where the table begins in the game's classes (Unity 2022).

    /// <param name="lines">Regexes for "Namespace.Type::Method", "callers " in front prints who calls them instead, "implements " in front of a regex for an interface prints the types that have it, "fields " in front also prints which fields a method may touch, which virtual methods it probably calls, which numbers it compares with and where it branches to. Names are as in the game, so an async body is in "Type/&lt;Method&gt;d__1::MoveNext".</param>
    public static void Print(ApplicationAnalysisContext app, IReadOnlyCollection<string> lines)
    {
        PrintCalls(app, lines.Where(l => !l.StartsWith(CallersOf) && !l.StartsWith(TypesWith) && !l.StartsWith(FieldsOf)).Select(ToRegex).ToList());
        PrintCalls(app, lines.Where(l => l.StartsWith(FieldsOf)).Select(l => ToRegex(l.Substring(FieldsOf.Length))).ToList(), true);
        var callersOf = lines.Where(l => l.StartsWith(CallersOf)).Select(l => ToRegex(l.Substring(CallersOf.Length))).ToList();
        if (callersOf.Count > 0)
            PrintCallers(app, callersOf);
        foreach (var pattern in lines.Where(l => l.StartsWith(TypesWith)).Select(l => ToRegex(l.Substring(TypesWith.Length))))
        foreach (var type in app.AllTypes.Where(t => t.InterfaceContexts.Any(i => pattern.IsMatch(i.FullName))))
            Console.WriteLine($"API implements {type.FullName}: {string.Join(", ", type.InterfaceContexts.Select(i => i.FullName))}");
    }

    private static Regex ToRegex(string line) => new($"^({line.Trim()})$");

    /// <summary>Prints who calls the named methods. Calls through interfaces, events and virtual methods cannot be seen.</summary>
    private static void PrintCallers(ApplicationAnalysisContext app, IReadOnlyCollection<Regex> patterns)
    {
        var targets = new Dictionary<ulong, string>();
        foreach (var method in app.AllTypes.SelectMany(t => t.Methods))
        {
            var name = NameOf(method);
            if (method.UnderlyingPointer != 0 && patterns.Any(p => p.IsMatch(name)))
                targets[method.UnderlyingPointer] = targets.TryGetValue(method.UnderlyingPointer, out var other) ? $"{other} | {name}" : name;
        }

        var callers = targets.Keys.ToDictionary(address => address, _ => new SortedSet<string>());
        foreach (var method in app.AllTypes.SelectMany(t => t.Methods).Where(m => m.UnderlyingPointer != 0))
        {
            method.EnsureRawBytes();
            var start = method.UnderlyingPointer;
            var bytes = method.RawBytes.ToArray();
            var decoder = Decoder.Create(64, new ByteArrayCodeReader(bytes), start);
            while (decoder.IP < start + (ulong)bytes.Length)
            {
                decoder.Decode(out var instruction);
                if (instruction.IsInvalid)
                    break;
                if ((instruction.IsCallNear || instruction.IsJmpShortOrNear) && callers.TryGetValue(instruction.NearBranchTarget, out var found) &&
                    instruction.NearBranchTarget != start)
                    found.Add(NameOf(method));
            }
        }

        foreach (var (address, name) in targets.OrderBy(t => t.Value))
        {
            Console.WriteLine($"API callers of {name}: {callers[address].Count}");
            foreach (var caller in callers[address].Take(MaxLines))
                Console.WriteLine($"API      {caller}");
        }
    }

    private static void PrintCalls(ApplicationAnalysisContext app, IReadOnlyCollection<Regex> patterns, bool fields = false)
    {
        foreach (var type in app.AllTypes)
        foreach (var method in type.Methods)
        {
            var name = NameOf(method);
            if (method.UnderlyingPointer != 0 && patterns.Any(p => p.IsMatch(name)))
                Print(app, method, name, fields);
        }
    }

    private static void Print(ApplicationAnalysisContext app, MethodAnalysisContext method, string name, bool withFields)
    {
        var fields = withFields ? FieldsNear(method.DeclaringType) : null;
        Console.WriteLine($"API calls {name}{(withFields && method.Definition != null ? $"  (virtual slot {method.Definition.slot})" : "")}");
        method.EnsureRawBytes();
        var start = method.UnderlyingPointer;
        var bytes = method.RawBytes.ToArray();
        var end = start + (ulong)bytes.Length;
        var decoder = Decoder.Create(64, new ByteArrayCodeReader(bytes), start);
        var numbers = new List<string>();
        var lines = 0;
        while (decoder.IP < end && lines < (withFields ? MaxLines * 8 : MaxLines))
        {
            decoder.Decode(out var instruction);
            if (instruction.IsInvalid)
                break;

            if (withFields && FieldNote(instruction, fields) is { } note)
            {
                Console.WriteLine($"API      {note}");
                lines++;
            }

            if (withFields && instruction.IsJccShortOrNear)
            {
                Console.WriteLine($"API      {instruction.IP - start:x}: if {instruction.ConditionCode} on to {instruction.NearBranchTarget - start:x}");
                lines++;
            }

            if (withFields && VirtualNote(instruction, method.DeclaringType) is { } call)
            {
                Console.WriteLine($"API      {instruction.IP - start:x}: {call}");
                lines++;
            }

            if (instruction.IsIPRelativeMemoryOperand)
            {
                var text = LiteralAt(instruction.IPRelativeMemoryAddress);
                if (text != null)
                {
                    Console.WriteLine($"API      text \"{text}\"");
                    lines++;
                }
            }
            else if (IsArgumentNumber(instruction, out var number))
            {
                numbers.Add(number);
            }

            if (instruction.FlowControl is not (FlowControl.Call or FlowControl.UnconditionalBranch) || !instruction.IsCallNear && !instruction.IsJmpShortOrNear)
                continue;
            var target = instruction.NearBranchTarget;
            if ((target < start || target >= end) && app.MethodsByAddress.TryGetValue(target, out var found) && found.Count > 0)
            {
                Console.WriteLine($"API      {(withFields ? $"{instruction.IP - start:x}: " : "")}{string.Join(" | ", found.Take(3).Select(NameOf))}{(numbers.Count > 0 ? "  [" + string.Join(" ", numbers) + "]" : "")}");
                lines++;
            }

            numbers.Clear();
        }
    }

    /// <summary>Fields of the type and of the types inside it by their place. An object of another type can have something else there, so it is only a hint.</summary>
    private static ILookup<int, string> FieldsNear(TypeAnalysisContext type) => type.NestedTypes.Prepend(type)
        .SelectMany(t => t.Fields.Where(f => !f.IsStatic && f.BackingData != null).Select(f => (Place: f.BackingData.FieldOffset, Name: t == type ? f.Name : $"{t.Name}.{f.Name}")))
        .ToLookup(f => f.Place, f => f.Name);

    private static string FieldNote(Instruction instruction, ILookup<int, string> fields)
    {
        var place = -1;
        for (var i = 0; i < instruction.OpCount && instruction.Mnemonic != Mnemonic.Lea; i++)
        {
            if (instruction.GetOpKind(i) == OpKind.Memory && instruction.MemoryBase is not (Register.RIP or Register.RSP or Register.RBP or Register.None) && instruction.MemoryIndex == Register.None)
                place = (int)instruction.MemoryDisplacement32;
        }

        var name = place == 0x18 ? "length?" : place > 0 && fields.Contains(place) ? string.Join("/", fields[place]) : null;
        if (instruction.Mnemonic == Mnemonic.Cmp)
        {
            var number = instruction.Op1Kind is OpKind.Immediate8 or OpKind.Immediate8to32 or OpKind.Immediate8to64 or OpKind.Immediate32 or OpKind.Immediate32to64 ? $" with {(int)instruction.GetImmediate(1)}" : "";
            return name == null && number is "" or " with 0" ? null : $"compares {name}{number}";
        }

        return name == null || name == "length?" ? null : $"{(instruction.Op0Kind == OpKind.Memory ? "sets" : "reads")} {name}";
    }

    /// <summary>A call through the table of virtual methods. The names are only right if the object is of this type.</summary>
    private static string VirtualNote(Instruction instruction, TypeAnalysisContext type)
    {
        if (!instruction.IsCallNearIndirect && !instruction.IsJmpNearIndirect || instruction.Op0Kind != OpKind.Memory || instruction.MemoryBase is Register.RIP or Register.None || instruction.MemoryIndex != Register.None)
            return null;
        var place = (int)instruction.MemoryDisplacement32 - VirtualTable;
        if (place < 0 || place % 16 != 0)
            return $"indirect call at {instruction.MemoryDisplacement32:x}";
        for (var at = type; at != null; at = at.BaseType)
        {
            if (at.Methods.FirstOrDefault(m => m.Definition != null && m.Definition.slot == place / 16) is { } found)
                return $"virtual {NameOf(found)}?";
        }

        return $"virtual call, slot {place / 16}";
    }

    /// <summary>A constant put into an argument register, such as "edx=1".</summary>
    private static bool IsArgumentNumber(Instruction instruction, out string text)
    {
        text = null;
        if (instruction.OpCount != 2 || instruction.Op0Kind != OpKind.Register)
            return false;
        var register = instruction.Op0Register.GetFullRegister32();
        if (register is not (Register.ECX or Register.EDX or Register.R8D or Register.R9D))
            return false;
        if (instruction.Mnemonic == Mnemonic.Xor && instruction.Op1Kind == OpKind.Register && instruction.Op1Register == instruction.Op0Register)
            text = $"{register}=0";
        else if (instruction.Mnemonic == Mnemonic.Mov && instruction.Op1Kind is OpKind.Immediate8 or OpKind.Immediate32)
            text = $"{register}={instruction.GetImmediate(1)}";
        return text != null;
    }

    private static string LiteralAt(ulong address)
    {
        try
        {
            return LibCpp2IlMain.GetLiteralByAddress(address);
        }
        catch (Exception)
        {
            return null; // Not a text.
        }
    }

    private static string NameOf(MethodAnalysisContext method) => $"{method.DeclaringType?.FullName}::{method.DefaultName}";
}
