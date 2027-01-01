using System.Runtime.InteropServices;
using XenoAtom.Drawing.Svg;
using XenoAtom.Drawing.Text;

namespace XenoAtom.Drawing.Gpu.Tests;

/// <summary>
/// Reads the machine code of all methods of the packages.
/// </summary>
[TestClass]
[TestCategory("Part3")]
public sealed class MachineCodeTests
{
    [TestMethod]
    [ArchitectureCondition(TestArchitectures.Arm64, IgnoreMessage = "Only the JIT for ARM64 makes such an address.")]
    public void NoField_IsClearedWithAnAddressThatTheCollectorDoesNotKnow()
    {
#if METAL
        var renderer = typeof(MetalRenderer);
#else
        var renderer = typeof(VulkanRenderer);
#endif
        string[] assemblies = [.. new[] { typeof(PointF64), typeof(Picture), renderer, typeof(FontFace), typeof(SvgPicture) }.Select(t => t.Assembly.Location)];
        var listing = Testing.MachineCode.Run(typeof(Drawing.MachineCode.Program).Assembly.Location, assemblies, "XenoAtom.Drawing.*:*", ("DOTNET_TieredCompilation", "0"));
        foreach (var type in new[] { "XenoAtom.Drawing.CellFrame:", "XenoAtom.Drawing.Gpu.FrameBuilder:", "XenoAtom.Drawing.Gpu.ImageCache:" })
        {
            Assert.IsTrue(listing.Exists(m => m.Method.StartsWith(type, StringComparison.Ordinal) && m.IsOptimized), type);
        }

        var errors = listing.SelectMany(m => m.FindClearsWithHiddenAddress().Select(place => $"{m.Method}: {place}")).ToArray();
        Assert.IsEmpty(errors, $"Clear these fields with FieldHelper.Clear:\n{string.Join('\n', errors)}");
    }

    [TestMethod]
    public void AClearWithAHiddenAddress_IsFound()
    {
        const string listing = """
            ; Assembly listing for method A:B():this (FullOpts)
            G_M1_IG01:                ;; offset=0x0000
                        add     x3, x19, #888
                        movi    v16.16b, #0
                        stp     q16, q16, [x3]
                        stp     q16, q16, [x3, #0x20]
                        mov     x3, #0x9C48
                        add     x3, x0, x3
                        stp     xzr, xzr, [x3]
                        add     x3, x19, #252
                        stp     xzr, xzr, [x3]
                        add     x3, x19, #244
                        stp     xzr, xzr, [x3]
                        add     x3, x19, #504
                        stp     xzr, xzr, [x3]
                        add     x3, x19, #888
                        stp     x1, x2, [x3]
                        add     x3, x2, #1,  LSL #12
                        stp     xzr, xzr, [x3]
                        add     x3, x2, #260
                        str     xzr, [x3]
                        strh    wzr, [x3, #0x08]
                        add     x3, x2, #264
                        str     xzr, [x3]
                        stur    xzr, [x3, #0x07]
                        add     x3, x2, #264
                        str     xzr, [x3]
                        str     wzr, [x3, #0x08]

            """;
        var code = Testing.MachineCode.Parse(listing, Architecture.Arm64, isWindows: false);
        string[] expected = ["64 bytes at 888", "16 bytes at 40008", "16 bytes at 252", "16 bytes at 4096", "10 bytes at 260", "15 bytes at 264"];
        CollectionAssert.AreEqual(expected, code.Single().FindClearsWithHiddenAddress());
    }
}
