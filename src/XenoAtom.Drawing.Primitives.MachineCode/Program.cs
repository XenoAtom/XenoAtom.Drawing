using System.Reflection;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.MachineCode;

/// <summary>
/// Lets the JIT compile all callers and the kernels of the library, or its code for paths, so that a test can read the machine code.
/// </summary>
public static class Program
{
    /// <summary>
    /// Gets the callers: the public static methods of all classes whose name ends with <c>Callers</c>. A new one needs nothing else.
    /// </summary>
    public static IEnumerable<MethodInfo> Callers => typeof(Program).Assembly.GetTypes()
        .Where(t => t.Name.EndsWith("Callers", StringComparison.Ordinal))
        .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly));

    /// <summary>
    /// Gets the kernels: the static methods of all classes of the library whose name ends with <c>Kernels</c>. A generic one is there once
    /// for each struct of its class that it can work with. A new one needs nothing else.
    /// </summary>
    public static IEnumerable<MethodInfo> Kernels => typeof(PointF64).Assembly.GetTypes()
        .Where(t => t.Name.EndsWith("Kernels", StringComparison.Ordinal))
        .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
        .SelectMany(m => m.IsGenericMethodDefinition ? Instantiate(m) : [m]);

    private static void Main(string[] args)
    {
        if (args is ["paths"])
        {
            PathWork.Run();
            return;
        }

        if (args is not ["tiered"])
        {
            // Without tiers, the first code of a method is the final one.
            foreach (var method in Callers.Concat(Kernels))
            {
                RuntimeHelpers.PrepareMethod(method.MethodHandle, [.. method.GetGenericArguments().Select(t => t.TypeHandle)]);
            }
            return;
        }

        Testing.MachineCode.CompileForHighestTier(Callers.Select(CreateCall).ToArray());
    }

    private static IEnumerable<MethodInfo> Instantiate(MethodInfo method)
    {
        var constraint = method.GetGenericArguments().Single().GetGenericParameterConstraints().Single(t => t.IsInterface);
        return method.DeclaringType!.GetNestedTypes(BindingFlags.NonPublic)
            .Where(t => t.IsValueType && t.IsAssignableTo(constraint))
            .Select(t => method.MakeGenericMethod(t));
    }

    private static Action CreateCall(MethodInfo caller)
    {
        var arguments = caller.GetParameters().Select(p => CreateArgument(p.ParameterType)).ToArray();
        return () => caller.Invoke(null, arguments);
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
