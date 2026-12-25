using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace ExpandedCore;

/// <summary>
/// Compiles what our code calls in the game before it is needed. The first call of a game method costs about 0.2 ms of compiling,
/// so a feature that begins something with many new calls made one long frame.
/// </summary>
public static class IlCalls
{
    private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)).ToDictionary(c => c.Value);

    public static IEnumerable<MethodBase> In(MethodBase method)
    {
        var body = method.GetMethodBody()?.GetILAsByteArray();
        if (body == null)
            yield break;
        var typeArguments = method.DeclaringType is { IsGenericType: true } type ? type.GetGenericArguments() : null;
        var arguments = method is MethodInfo { IsGenericMethod: true } ? method.GetGenericArguments() : null;
        for (var at = 0; at < body.Length;)
        {
            short value = body[at++];
            if (value == 0xFE)
                value = unchecked((short)(0xFE00 | body[at++]));
            if (!Codes.TryGetValue(value, out var code))
                yield break;
            if (code.OperandType == OperandType.InlineMethod)
            {
                MethodBase called = null;
                try
                {
                    called = method.Module.ResolveMethod(BitConverter.ToInt32(body, at), typeArguments, arguments);
                }
                catch (Exception)
                {
                    // Something this version of the game does not have.
                }

                if (called != null)
                    yield return called;
            }

            at += code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(body, at),
                _ => 4,
            };
        }
    }

    /// <summary>Lists and searches of .NET over our own or the game's value types exist nowhere yet, unlike all others.</summary>
    private static bool HasOwnNumbers(MethodBase method) =>
        (method.DeclaringType is { IsGenericType: true } type ? type.GetGenericArguments() : Type.EmptyTypes)
        .Concat(method.IsGenericMethod ? method.GetGenericArguments() : Type.EmptyTypes)
        .Any(t => t is { IsValueType: true, IsPrimitive: false });

    /// <returns>How many were compiled.</returns>
    public static int Compile(IEnumerable<MethodBase> methods, Func<Assembly, bool> wanted)
    {
        var done = new HashSet<MethodBase>();
        foreach (var called in methods.SelectMany(In))
        {
            if (called.IsAbstract || called.ContainsGenericParameters || called.DeclaringType is not { ContainsGenericParameters: false } type || !(wanted(type.Assembly) || HasOwnNumbers(called)) || !done.Add(called))
                continue;
            try
            {
                var generic = (type.IsGenericType ? type.GetGenericArguments() : Type.EmptyTypes).Concat(called.IsGenericMethod ? called.GetGenericArguments() : Type.EmptyTypes).Select(t => t.TypeHandle).ToArray();
                if (generic.Length == 0)
                    RuntimeHelpers.PrepareMethod(called.MethodHandle);
                else
                    RuntimeHelpers.PrepareMethod(called.MethodHandle, generic);
            }
            catch (Exception)
            {
                done.Remove(called); // Then it is compiled when it is used, as usual.
            }
        }

        return done.Count;
    }
}
