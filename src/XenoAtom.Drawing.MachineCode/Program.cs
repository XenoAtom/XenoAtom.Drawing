using System.Reflection;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.MachineCode;

/// <summary>
/// Lets the JIT compile the kernels of the tiles, or all methods of the assemblies whose paths are the arguments, so that a test can read their machine code.
/// </summary>
public static class Program
{
    /// <summary>
    /// Gets the kernels: the static methods of all classes whose name is <c>Tile…Kernels</c>. A new one needs nothing else. The kernels of the
    /// bitmaps are not there: their loops go over rows, and call a method for each one.
    /// </summary>
    public static IEnumerable<MethodInfo> Kernels => typeof(Picture).Assembly.GetTypes()
        .Where(t => t.Name.StartsWith("Tile", StringComparison.Ordinal) && t.Name.EndsWith("Kernels", StringComparison.Ordinal))
        .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly));

    private static void Main(string[] args)
    {
        // Without tiers, the first code of a method is the final one.
        foreach (var method in args.Length == 0 ? Kernels : args.SelectMany(path => GetMethods(Assembly.LoadFrom(path))))
        {
            RuntimeHelpers.PrepareMethod(method.MethodHandle);
        }
    }

    // Those that are not generic.
    private static IEnumerable<MethodBase> GetMethods(Assembly assembly)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        return assembly.GetTypes()
            .SelectMany(t => t.GetMethods(all).Concat<MethodBase>(t.GetConstructors(all)))
            .Where(m => !m.ContainsGenericParameters && !m.DeclaringType!.ContainsGenericParameters && m.GetMethodBody() is not null);
    }
}
