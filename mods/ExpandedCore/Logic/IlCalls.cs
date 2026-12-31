using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace ExpandedCore;

/// <summary>
/// Compiles what our code calls before it is needed. The first call of a game method costs about 0.2 ms of compiling,
/// so a feature that begins something with many new calls made one long frame. Three more things are only compiled at first use:
/// what runs once before a type is used (long for the large types of the game), lists and searches of .NET over numbers and structs,
/// which exist nowhere yet, and our own generic methods.
/// </summary>
public static class IlCalls
{
    private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)).ToDictionary(c => c.Value);

    public static IEnumerable<MethodBase> In(MethodBase method) => Members(method).OfType<MethodBase>();

    /// <summary>The methods a method calls and the fields it uses.</summary>
    private static IEnumerable<MemberInfo> Members(MethodBase method)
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
            if (code.OperandType is OperandType.InlineMethod or OperandType.InlineField)
            {
                MemberInfo used = null;
                try
                {
                    used = method.Module.ResolveMember(BitConverter.ToInt32(body, at), typeArguments, arguments);
                }
                catch (Exception)
                {
                    // Something this version of the game does not have.
                }

                if (used != null)
                    yield return used;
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

    /// <returns>How many were compiled.</returns>
    /// <param name="wanted">The assemblies whose methods are not compiled yet, such as those of the game.</param>
    /// <param name="done">Told about each one.</param>
    public static int Compile(IEnumerable<MethodBase> methods, Func<Assembly, bool> wanted, Action<MethodBase> done = null) => new Walk(wanted, done).Go(methods);

    private sealed class Walk
    {
        private const int Most = 100000; // Never reached (tools/CompileAhead counts them), but a generic method that calls itself with ever larger types would not end.
        private static readonly string[] Hidden = { "GetEnumerator", "MoveNext", "get_Current", "Dispose", "get_Count", "CopyTo", "Equals", "GetHashCode", "Compare", "CompareTo" };
        private const BindingFlags Own = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

        private readonly Func<Assembly, bool> _wanted;
        private readonly Action<MethodBase> _tell;
        private readonly HashSet<MethodBase> _done = new();
        private readonly HashSet<Type> _types = new();
        private readonly Queue<MethodBase> _toRead = new();
        private Assembly _ours;
        private int _compiled;

        public Walk(Func<Assembly, bool> wanted, Action<MethodBase> done) => (_wanted, _tell) = (wanted, done);

        public int Go(IEnumerable<MethodBase> methods)
        {
            foreach (var method in methods)
            {
                _ours = method.Module.Assembly;
                Read(method);
                while (_toRead.TryDequeue(out var next))
                    Read(next);
            }

            return _compiled;
        }

        private void Read(MethodBase method)
        {
            foreach (var member in Members(method))
            {
                if (member is MethodBase called)
                    Add(called);
                else
                    AddType(member.DeclaringType);
            }
        }

        private void Add(MethodBase called)
        {
            if (called.ContainsGenericParameters || called.DeclaringType is not { ContainsGenericParameters: false } type)
                return;
            var isGeneric = type.IsGenericType || called.IsGenericMethod;
            if (!_wanted(type.Assembly) && !HasNumbers(called))
                return;
            AddType(type);
            if (called.IsAbstract || _compiled >= Most || !_done.Add(called))
                return;
            if (called is MethodInfo { ReturnType: { IsClass: true } made } && _wanted(made.Assembly) && !made.IsArray)
            {
                // The game's side hands out an address, the object of .NET for it is made then.
                AddType(made);
                if (made.GetConstructor(Own, null, new[] { typeof(IntPtr) }, null) is { } maker)
                    Prepare(maker);
            }

            // What a generic method calls depends on its types, so it is not compiled either. Our constructors are not among the methods asked for.
            if (Prepare(called) && (isGeneric || (called.IsConstructor && type.Assembly == _ours)))
                _toRead.Enqueue(called);
        }

        private void AddType(Type type)
        {
            for (; type != null && type != typeof(object); type = type.BaseType)
            {
                if (type.ContainsGenericParameters || type.IsArray || type.IsPointer || type.IsByRef || !_types.Add(type))
                    return;
                var hasNumbers = type.IsGenericType && type.GetGenericArguments().Any(t => t.IsValueType);
                if (type.IsGenericType)
                {
                    foreach (var part in type.GetGenericArguments())
                        AddType(part);
                }

                if (!hasNumbers && !_wanted(type.Assembly))
                    return;
                // Compiled only. It still runs when the type is used for the first time.
                if (type.TypeInitializer is { } first && Prepare(first) && type.Assembly == _ours)
                    _toRead.Enqueue(first);
                if (hasNumbers && !type.IsInterface && !_wanted(type.Assembly))
                    AddHidden(type);
            }
        }

        /// <summary>Called through interfaces, so nothing in the code names them: steps through a list, comparing.</summary>
        private void AddHidden(Type type)
        {
            foreach (var method in type.GetMethods(Own))
            {
                if (method.IsVirtual && (!type.IsVisible || Hidden.Any(name => method.Name.EndsWith(name))))
                    Add(method);
            }

            // .NET picks these while it runs.
            if (type.GetProperty("Default", BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly) is not { } picks)
                return;
            try
            {
                AddType(picks.GetValue(null)?.GetType());
            }
            catch (Exception)
            {
                // Then they are compiled when they are used.
            }
        }

        private bool Prepare(MethodBase method)
        {
            try
            {
                var generic = (method.DeclaringType is { IsGenericType: true } type ? type.GetGenericArguments() : Type.EmptyTypes)
                    .Concat(method.IsGenericMethod ? method.GetGenericArguments() : Type.EmptyTypes).Select(t => t.TypeHandle).ToArray();
                if (generic.Length == 0)
                    RuntimeHelpers.PrepareMethod(method.MethodHandle);
                else
                    RuntimeHelpers.PrepareMethod(method.MethodHandle, generic);
                _compiled++;
                _tell?.Invoke(method);
                return true;
            }
            catch (Exception)
            {
                return false; // Then it is compiled when it is used, as usual.
            }
        }

        private static bool HasNumbers(MethodBase method) =>
            (method.DeclaringType is { IsGenericType: true } type ? type.GetGenericArguments() : Type.EmptyTypes)
            .Concat(method.IsGenericMethod ? method.GetGenericArguments() : Type.EmptyTypes).Any(t => t.IsValueType);
    }
}
