using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security;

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
            if (method.ContainsGenericParameters || method.DeclaringType!.ContainsGenericParameters)
            {
                PrepareGenericMethod(method);
            }
            else
            {
                RuntimeHelpers.PrepareMethod(method.MethodHandle);
            }
        }
    }

    // A few types stand for all: the code depends on the size of a field. Methods that want an interface of ours stay out.
    private static void PrepareGenericMethod(MethodBase method)
    {
        Type[] parameters = [.. method.DeclaringType!.GetGenericArguments(), .. method.IsGenericMethod ? method.GetGenericArguments() : []];
        foreach (var argument in new[] { typeof(string), typeof(DayOfWeek), typeof(Guid), typeof(LargeValue) })
        {
            try
            {
                RuntimeHelpers.PrepareMethod(method.MethodHandle, [.. parameters.Select(_ => argument.TypeHandle)]);
            }
            catch (Exception exception) when (exception is ArgumentException or TypeLoadException or VerificationException or InvalidProgramException)
            {
                // It allows other types only.
            }
        }
    }

    private static IEnumerable<MethodBase> GetMethods(Assembly assembly)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        return assembly.GetTypes()
            .SelectMany(t => t.GetMethods(all).Concat<MethodBase>(t.GetConstructors(all)))
            .Where(m => m.GetMethodBody() is not null);
    }

    [InlineArray(40)]
    private struct LargeValue
    {
        private int _first;
    }
}
