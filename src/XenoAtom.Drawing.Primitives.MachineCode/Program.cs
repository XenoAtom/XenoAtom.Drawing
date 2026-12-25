using System.Reflection;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.MachineCode;

/// <summary>
/// Lets the JIT compile all callers, so that a test can read their machine code.
/// </summary>
public static class Program
{
    /// <summary>
    /// Gets the callers: the public static methods of all classes whose name ends with <c>Callers</c>. A new one needs nothing else.
    /// </summary>
    public static IEnumerable<MethodInfo> Callers => typeof(Program).Assembly.GetTypes()
        .Where(t => t.Name.EndsWith("Callers", StringComparison.Ordinal))
        .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly));

    private static void Main(string[] args)
    {
        if (args is not ["tiered"])
        {
            // Without tiers, the first code of a method is the final one.
            foreach (var caller in Callers)
            {
                RuntimeHelpers.PrepareMethod(caller.MethodHandle);
            }
            return;
        }

        foreach (var caller in Callers)
        {
            var arguments = caller.GetParameters().Select(p => CreateArgument(p.ParameterType)).ToArray();
            for (var i = 0; i < 3; i++)
            {
                for (var j = 0; j < 40; j++)
                {
                    caller.Invoke(null, arguments);
                }
                Testing.MachineCode.WaitForCompiler();
            }
        }
    }

    private static object CreateArgument(Type type)
    {
        if (type.IsByRef)
        {
            type = type.GetElementType()!;
        }
        return type.IsArray ? Array.CreateInstance(type.GetElementType()!, 4) : Activator.CreateInstance(type)!;
    }
}
