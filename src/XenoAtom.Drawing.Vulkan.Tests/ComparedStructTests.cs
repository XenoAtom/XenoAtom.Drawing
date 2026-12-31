using System.Reflection;
using System.Runtime.CompilerServices;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>
/// Structs that are compared by all of their bytes. A byte that belongs to no field can contain anything, because no code has to write it. Then two equal
/// values differ at random, and the lists of a frame in which nothing changed are made again.
/// </summary>
[TestClass]
[TestCategory("Part1")]
public sealed class ComparedStructTests
{
    // Those of AreSame in FrameBuilder.Seamless.cs, and the points that GeometryPath compares. Who compares another one by its bytes adds it here.
    private static readonly Type[] s_types = [typeof(GpuInstance), typeof(GpuDraw), typeof(FrameBuilder.ClipState), typeof(GpuShape), typeof(PointF64)];

    [TestMethod]
    public void StructsComparedByTheirBytes_HaveNoUnusedBytes()
    {
        foreach (var type in s_types)
        {
            Assert.AreEqual(RuntimeHelpers.SizeOf(type.TypeHandle), GetSizeOfFields(type), $"{type.Name} has bytes that belong to no field.");
        }

        // A stop of a gradient has some, which shows that this finds them. So the key of GradientPiecesCache compares its fields.
        Assert.IsLessThan(RuntimeHelpers.SizeOf(typeof(GradientStop).TypeHandle), GetSizeOfFields(typeof(GradientStop)));
    }

    private static int GetSizeOfFields(Type type) => type.IsPrimitive || type.IsEnum
        ? RuntimeHelpers.SizeOf(type.TypeHandle)
        : type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Sum(static field => GetSizeOfFields(field.FieldType));
}
