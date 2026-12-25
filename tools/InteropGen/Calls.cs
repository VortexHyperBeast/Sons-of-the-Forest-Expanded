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

    /// <param name="patterns">Regexes for "Namespace.Type::Method". Names are as in the game, so an async body is in "Type/&lt;Method&gt;d__1::MoveNext".</param>
    public static void Print(ApplicationAnalysisContext app, IReadOnlyCollection<Regex> patterns)
    {
        foreach (var type in app.AllTypes)
        foreach (var method in type.Methods)
        {
            var name = NameOf(method);
            if (method.UnderlyingPointer != 0 && patterns.Any(p => p.IsMatch(name)))
                Print(app, method, name);
        }
    }

    private static void Print(ApplicationAnalysisContext app, MethodAnalysisContext method, string name)
    {
        Console.WriteLine($"API calls {name}");
        method.EnsureRawBytes();
        var start = method.UnderlyingPointer;
        var bytes = method.RawBytes.ToArray();
        var end = start + (ulong)bytes.Length;
        var decoder = Decoder.Create(64, new ByteArrayCodeReader(bytes), start);
        var numbers = new List<string>();
        var lines = 0;
        while (decoder.IP < end && lines < MaxLines)
        {
            decoder.Decode(out var instruction);
            if (instruction.IsInvalid)
                break;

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
                Console.WriteLine($"API      {string.Join(" | ", found.Take(3).Select(NameOf))}{(numbers.Count > 0 ? "  [" + string.Join(" ", numbers) + "]" : "")}");
                lines++;
            }

            numbers.Clear();
        }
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
