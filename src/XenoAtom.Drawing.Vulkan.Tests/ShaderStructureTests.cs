using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Compares the structures in C# with the ones in the compiled shaders.</summary>
[TestClass]
[TestCategory("Part6")]
public sealed class ShaderStructureTests
{
    [TestMethod]
    public void ImageFlags_MatchTheShaderAndLeaveTheWindowSeparate()
    {
        using var stream = typeof(ShaderStructureTests).Assembly.GetManifestResourceStream("Image.glsl");
        Assert.IsNotNull(stream);
        using var reader = new StreamReader(stream);
        var shader = reader.ReadToEnd();
        Check("FlagWindow", GpuImage.WindowFlag);
        var tinted = new GpuImage();
        tinted.SetTint(0);
        Check("FlagTint", tinted.Flags);
        Assert.AreEqual(0u, tinted.Flags & GpuImage.WindowFlag);
        Assert.AreEqual(ImageColors.Srgb, GpuImage.GetColors(tinted.Flags));
        Check("FlagExtendedRange", Bits(ImageColors.Extended));
        Check("FlagDisplayP3", Bits(ImageColors.DisplayP3));
        Check("FlagEncodedAlpha", Bits(ImageColors.EncodedAlpha));
        Check("FlagDecodedAlpha", Bits(ImageColors.DecodedAlpha) ^ Bits(ImageColors.EncodedAlpha));

        foreach (var colors in Enum.GetValues<ImageColors>())
        {
            var flags = GpuImage.CreateFlags(default, colors, default);
            Assert.AreEqual(0u, flags & GpuImage.WindowFlag);
            Assert.AreEqual(colors, GpuImage.GetColors(flags | GpuImage.WindowFlag));
            Assert.IsTrue(GpuImage.IsRare(flags | GpuImage.WindowFlag));
        }

        static uint Bits(ImageColors colors) => GpuImage.CreateFlags(default, colors, default) ^ GpuImage.CreateFlags(default, ImageColors.Srgb, default);
        void Check(string name, uint bits) => StringAssert.Contains(shader, $"const uint {name} = 0x{bits:X8}u;");
    }

    [TestMethod]
    public void Structures_AreTheSameInTheShaders()
    {
        var vertex = ReadBuffers(CompiledShaders.Shaders.Shape_vert);
        Check<GpuInstance>(vertex[0]);
        Check<GpuDraw>(vertex[1]);
        Check<GpuClip>(vertex[2]);
        var fragment = ReadBuffers(CompiledShaders.Shaders.Shape_frag);
        Check<GpuShape>(fragment[3]);
        Check<GpuPaint>(fragment[6]);
        CheckStops(fragment[7]);
        Assert.AreEqual(Unsafe.SizeOf<TileEdge>(), fragment[4].Single().Stride);
        Check<GpuShape>(ReadBuffers(CompiledShaders.Shaders.SubpixelShape_frag)[3]);
        Check<GpuCell>(ReadBuffers(CompiledShaders.Shaders.SeamlessShapes_vert)[9]);
        foreach (var seamless in new[] { ReadBuffers(CompiledShaders.Shaders.SeamlessShapesWithImage_frag), ReadBuffers(CompiledShaders.Shaders.SeamlessShapesWithImages_frag) })
        {
            Check<GpuInstance>(seamless[0]);
            Check<GpuDraw>(seamless[1]);
            Check<GpuClip>(seamless[2]);
            Check<GpuCellEntry>(seamless[8]);
        }
        var solid = ReadBuffers(CompiledShaders.Shaders.Solid_vert);
        Check<GpuInstance>(solid[0]);
        Check<GpuDraw>(solid[1]);
        Check<GpuClip>(solid[2]);
        Check<GpuPaint>(ReadBuffers(CompiledShaders.Shaders.Solid_frag)[6]);
        CheckStops(ReadBuffers(CompiledShaders.Shaders.Solid_frag)[7]);
        Check<GpuPaint>(ReadBuffers(CompiledShaders.Shaders.Area_frag)[6]);
        foreach (var paints in new[]
                 {
                     ReadBuffers(CompiledShaders.Shaders.ShapeWithImage_frag), ReadBuffers(CompiledShaders.Shaders.ShapeWithImages_frag),
                     ReadBuffers(CompiledShaders.Shaders.SolidWithImage_frag), ReadBuffers(CompiledShaders.Shaders.SolidWithImages_frag),
                     ReadBuffers(CompiledShaders.Shaders.AreaWithImage_frag), ReadBuffers(CompiledShaders.Shaders.AreaWithImages_frag),
                     ReadBuffers(CompiledShaders.Shaders.SubpixelShapeWithImage_frag), ReadBuffers(CompiledShaders.Shaders.SubpixelShapeWithImages_frag),
                     ReadBuffers(CompiledShaders.Shaders.SeamlessShapesWithImage_frag), ReadBuffers(CompiledShaders.Shaders.SeamlessShapesWithImages_frag),
                     ReadBuffers(CompiledShaders.Shaders.BlendedShapeWithImage_frag), ReadBuffers(CompiledShaders.Shaders.BlendedShapeWithImages_frag),
                     ReadBuffers(CompiledShaders.Shaders.CopyBlendedShapeWithImage_frag), ReadBuffers(CompiledShaders.Shaders.CopyBlendedShapeWithImages_frag),
                 })
        {
            // Images and filters are among the paints. The place of the fourth member of a filter is the one of its flags.
            Assert.AreEqual(3, paints[6].Count());
            if (paints.Contains(3))
            {
                Check<GpuShape>(paints[3]);
            }
            Check<GpuPaint>(paints[6].MinBy(static buffer => buffer.Offsets.Length));
            Check<GpuFilter>(paints[6].Single(IsFilter));
            Check<GpuImage>(paints[6].Where(static buffer => !IsFilter(buffer)).MaxBy(static buffer => buffer.Offsets.Length));
            CheckStops(paints[7]);
        }
        foreach (var step in new[] { ReadBuffers(CompiledShaders.Shaders.FilterStepWithImage_frag), ReadBuffers(CompiledShaders.Shaders.FilterStepWithImages_frag) })
        {
            Check<GpuFilter>(step[6].Single(IsFilter));
            Check<GpuGradientStop>(step[7]);
        }
        var atlas = ReadBuffers(CompiledShaders.Shaders.Atlas_comp);
        Check<GpuAtlasTile>(atlas[0]);
        Assert.AreEqual(Unsafe.SizeOf<TileEdge>(), atlas[1].Single().Stride);
        foreach (var image in new[] { ReadBuffers(CompiledShaders.Shaders.ImageRead8_comp), ReadBuffers(CompiledShaders.Shaders.ImageReduce16_comp) })
        {
            Check<GpuImageJob>(image[0]);
            Check<GpuImageBlock>(image[1]);
        }
        foreach (var video in new[] { ReadBuffers(CompiledShaders.Shaders.VideoPlanes8_comp), ReadBuffers(CompiledShaders.Shaders.VideoTextures16_comp) })
        {
            Check<GpuVideoJob>(video[0]);
        }
        foreach (var videoRollOff in new[] { ReadBuffers(CompiledShaders.Shaders.VideoPlanes16RollOff_comp), ReadBuffers(CompiledShaders.Shaders.VideoTextures16RollOff_comp) })
        {
            Check<GpuVideoRollOffJob>(videoRollOff[0]);
        }
        Check<GpuGainMapJob>(ReadBuffers(CompiledShaders.Shaders.GainMap_comp)[0]);
        Check<GpuRollOffJob>(ReadBuffers(CompiledShaders.Shaders.RollOff_comp)[0]);
    }

    [TestMethod]
    [DataRow(16u, 128u)] // What each device has at least
    [DataRow(1u << 20, 200u)]
    [DataRow(96u, 1u << 20)]
    public void ImageArray_LeavesRoomForAllOtherResources(uint maxTextures, uint maxResources)
    {
        var images = ImageArray.GetFreeTextures(VulkanRenderer.ResourcesWithImages, maxTextures, maxResources);
        var shaders = typeof(CompiledShaders.Shaders).GetProperties().Where(static property => property.Name.EndsWith("WithImages_frag", StringComparison.Ordinal)).ToArray();
        Assert.IsGreaterThan(5, shaders.Length);
        var hasUsedAll = false;
        foreach (var shader in shaders)
        {
            var (textures, buffers) = CountOtherResources(shader.GetMethod!.CreateDelegate<Func<CompiledShaders.CompressedShader>>()().Decompress());
            Assert.IsLessThanOrEqualTo(maxTextures, images + textures, shader.Name);
            var resources = images + textures + buffers + 1; // With the target of its color
            Assert.IsLessThanOrEqualTo(maxResources, resources, shader.Name);
            hasUsedAll |= images + textures == maxTextures || resources == maxResources;
        }
        Assert.IsTrue(hasUsedAll, "A device allows more images.");
    }

    [TestMethod]
    public void TexturesOfAnArray_AreMarkedWhereTheyAreLoaded()
    {
        var count = 0;
        foreach (var shader in typeof(CompiledShaders.Shaders).GetProperties().Where(static property => property.PropertyType == typeof(CompiledShaders.CompressedShader)))
        {
            var (marked, unmarked, markedCopies) = CountLoadedTextures(shader.GetMethod!.CreateDelegate<Func<CompiledShaders.CompressedShader>>()().Decompress());
            Assert.AreEqual(0, markedCopies, $"{shader.Name}: a compiler of AMD loses the mark of a copy");
            if (shader.Name.StartsWith("Area", StringComparison.Ordinal))
            {
                continue; // A draw call has one texture there
            }
            Assert.AreEqual(0, unmarked, shader.Name);
            Assert.AreEqual(shader.Name.EndsWith("WithImages_frag", StringComparison.Ordinal), marked > 0, shader.Name);
            count += marked;
        }
        Assert.IsGreaterThan(0, count);
    }

    // The textures that a shader loads from an array, with the mark that two pixels can have different ones and without it, and the marked copies of textures.
    private static (int Marked, int Unmarked, int MarkedCopies) CountLoadedTextures(ReadOnlySpan<byte> code)
    {
        const int OpTypeImage = 25, OpTypeSampledImage = 27, OpLoad = 61, OpAccessChain = 65, OpInBoundsAccessChain = 66, OpDecorate = 71, OpCopyObject = 83;
        const int DecorationNonUniform = 5300;
        var (textures, marks, elements) = (new HashSet<int>(), new HashSet<int>(), new HashSet<int>());
        var (marked, unmarked, markedCopies) = (0, 0, 0);
        var words = MemoryMarshal.Cast<byte, int>(code);
        for (var i = 5; i < words.Length; i += words[i] >> 16)
        {
            var arguments = words.Slice(i + 1, (words[i] >> 16) - 1);
            switch (words[i] & 0xFFFF)
            {
                case OpDecorate when arguments[1] == DecorationNonUniform:
                    marks.Add(arguments[0]);
                    break;
                case OpTypeImage or OpTypeSampledImage:
                    textures.Add(arguments[0]);
                    break;
                case OpAccessChain or OpInBoundsAccessChain:
                    elements.Add(arguments[1]);
                    break;
                case OpLoad when textures.Contains(arguments[0]) && elements.Contains(arguments[2]):
                    _ = marks.Contains(arguments[1]) ? marked++ : unmarked++;
                    break;
                case OpCopyObject when textures.Contains(arguments[0]) && marks.Contains(arguments[1]):
                    markedCopies++;
                    break;
            }
        }
        return (marked, unmarked, markedCopies);
    }

    // The textures and the buffers of a shader, without the set of the images. Two buffers can share a binding.
    private static (uint Textures, uint Buffers) CountOtherResources(ReadOnlySpan<byte> code)
    {
        const int OpTypeImage = 25, OpTypePointer = 32, OpVariable = 59, OpDecorate = 71;
        const int DecorationBinding = 33, DecorationDescriptorSet = 34;
        const int SetOfImages = 1;
        var (images, pointers, variables) = (new HashSet<int>(), new Dictionary<int, int>(), new Dictionary<int, int>());
        var (sets, bindings) = (new Dictionary<int, int>(), new Dictionary<int, int>());
        var words = MemoryMarshal.Cast<byte, int>(code);
        for (var i = 5; i < words.Length; i += words[i] >> 16)
        {
            var arguments = words.Slice(i + 1, (words[i] >> 16) - 1);
            switch (words[i] & 0xFFFF)
            {
                case OpTypeImage:
                    images.Add(arguments[0]);
                    break;
                case OpTypePointer:
                    pointers[arguments[0]] = arguments[2];
                    break;
                case OpVariable:
                    variables[arguments[1]] = arguments[0];
                    break;
                case OpDecorate when arguments[1] == DecorationDescriptorSet:
                    sets[arguments[0]] = arguments[2];
                    break;
                case OpDecorate when arguments[1] == DecorationBinding:
                    bindings[arguments[0]] = arguments[2];
                    break;
            }
        }
        var others = sets.Where(static set => set.Value != SetOfImages).DistinctBy(set => (set.Value, bindings[set.Key])).ToLookup(set => images.Contains(pointers[variables[set.Key]]));
        return ((uint)others[true].Count(), (uint)others[false].Count());
    }

    private static bool IsFilter((int Stride, int[] Offsets) buffer) => buffer.Offsets[3] == (int)Marshal.OffsetOf<GpuFilter>(nameof(GpuFilter.Flags));

    private static void Check<T>(IEnumerable<(int Stride, int[] Offsets)> buffers) where T : unmanaged => Check<T>(buffers.Single());

    // The stops, and the same buffer as the vectors that GradientPieces writes there.
    private static void CheckStops(IEnumerable<(int Stride, int[] Offsets)> buffers)
    {
        var vectors = buffers.Single(static buffer => buffer.Offsets.Length == 0);
        Assert.AreEqual((Unsafe.SizeOf<Vector4>(), 4 * vectors.Stride, 2 * vectors.Stride), (vectors.Stride, Unsafe.SizeOf<GradientPiece>(), Unsafe.SizeOf<GpuGradientStop>()));
        Check<GpuGradientStop>(buffers.Single(static buffer => buffer.Offsets.Length > 0));
    }

    private static void Check<T>((int Stride, int[] Offsets) buffer) where T : unmanaged
    {
        Assert.AreEqual(Unsafe.SizeOf<T>(), buffer.Stride, $"The size of {typeof(T).Name}");

        // A vector in the shader can be several fields here, and a C# struct can embed another layout struct (e.g., GpuVideoRollOffJob).
        var offsets = CollectOffsets(typeof(T), 0).ToArray();
        CollectionAssert.IsSubsetOf(buffer.Offsets, offsets, $"{typeof(T).Name}: {string.Join(", ", buffer.Offsets)} in the shader, {string.Join(", ", offsets)} in C#");
        Assert.IsNotEmpty(buffer.Offsets);
    }

    private static IEnumerable<int> CollectOffsets(Type type, int baseOffset)
    {
        foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            var offset = baseOffset + (int)Marshal.OffsetOf(type, field.Name);
            yield return offset;
            if (field.FieldType is { IsValueType: true, IsPrimitive: false, IsEnum: false } nested && nested.Namespace?.StartsWith("XenoAtom.Drawing", StringComparison.Ordinal) == true)
            {
                foreach (var child in CollectOffsets(nested, offset))
                {
                    yield return child;
                }
            }
        }
    }

    // For each binding, the distance between two elements of its array, and where the members of an element are. Two buffers can share a binding.
    private static ILookup<int, (int Stride, int[] Offsets)> ReadBuffers(CompiledShaders.CompressedShader shader)
    {
        const int OpTypeRuntimeArray = 29, OpTypeStruct = 30, OpTypePointer = 32, OpVariable = 59, OpDecorate = 71, OpMemberDecorate = 72;
        const int DecorationArrayStride = 6, DecorationBinding = 33, DecorationOffset = 35;
        var types = new Dictionary<int, int[]>();
        var variables = new Dictionary<int, int>();
        var (strides, bindings, offsets) = (new Dictionary<int, int>(), new Dictionary<int, int>(), new Dictionary<int, SortedDictionary<int, int>>());
        var words = MemoryMarshal.Cast<byte, int>(shader.Decompress().AsSpan());
        for (var i = 5; i < words.Length; i += words[i] >> 16)
        {
            var arguments = words.Slice(i + 1, (words[i] >> 16) - 1);
            switch (words[i] & 0xFFFF)
            {
                case OpTypeRuntimeArray or OpTypeStruct:
                    types[arguments[0]] = arguments[1..].ToArray();
                    break;
                case OpTypePointer:
                    types[arguments[0]] = [arguments[2]];
                    break;
                case OpVariable:
                    variables[arguments[1]] = arguments[0];
                    break;
                case OpDecorate when arguments[1] == DecorationArrayStride:
                    strides[arguments[0]] = arguments[2];
                    break;
                case OpDecorate when arguments[1] == DecorationBinding:
                    bindings[arguments[0]] = arguments[2];
                    break;
                case OpMemberDecorate when arguments[2] == DecorationOffset:
                    offsets.TryAdd(arguments[0], []);
                    offsets[arguments[0]][arguments[1]] = arguments[3];
                    break;
            }
        }

        // A variable points to a block, whose only member is an array of the elements, or to an image.
        return bindings.Where(binding => offsets.ContainsKey(types[variables[binding.Key]][0])).ToLookup(binding => binding.Value, binding =>
        {
            var array = types[types[variables[binding.Key]][0]][0];
            return (strides[array], offsets.TryGetValue(types[array][0], out var members) ? members.Values.ToArray() : []);
        });
    }
}
