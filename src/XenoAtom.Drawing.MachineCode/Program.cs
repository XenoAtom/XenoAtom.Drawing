using System.Reflection;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.MachineCode;

/// <summary>
/// Lets the JIT compile the kernels of the tiles, so that a test can read their machine code.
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

    private static void Main()
    {
        // Without tiers, the first code of a method is the final one.
        foreach (var method in Kernels)
        {
            RuntimeHelpers.PrepareMethod(method.MethodHandle);
        }
    }
}
