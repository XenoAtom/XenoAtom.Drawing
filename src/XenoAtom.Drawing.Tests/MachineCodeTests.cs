using XenoAtom.Drawing.MachineCode;

namespace XenoAtom.Drawing.Tests;

/// <summary>
/// Reads the machine code of the kernels of the tiles: their loops keep all values in registers, and call nothing. A new kernel is tested
/// without a change here.
/// </summary>
[TestClass]
public sealed class MachineCodeTests
{
    [TestMethod]
    public void Kernels_StayInRegisters() => CheckKernels();

    [TestMethod]
    [ArchitectureCondition(TestArchitectures.X64, IgnoreMessage = "Only x64 has AVX.")]
    public void Kernels_StayInRegisters_WithoutAvx() => CheckKernels(("DOTNET_EnableAVX", "0"));

    [TestMethod]
    [ArchitectureCondition(TestArchitectures.X64, IgnoreMessage = "Only x64 has AVX-512.")]
    public void Kernels_StayInRegisters_WithoutAvx512() => CheckKernels(("DOTNET_EnableAVX512", "0"));

    private static void CheckKernels(params (string, string)[] environment)
    {
        var listing = Testing.MachineCode.Run(typeof(Program).Assembly.Location, [], "*.Tile*Kernels:*", [("DOTNET_TieredCompilation", "0"), .. environment]);
        var found = string.Join("\n", listing);
        Assert.IsTrue(listing.TrueForAll(m => m.IsOptimized), found);
        Assert.IsTrue(listing.Exists(m => m.HasLoop), found);
        foreach (var kernel in Program.Kernels)
        {
            Assert.IsTrue(listing.Exists(m => m.Method.StartsWith($"{kernel.DeclaringType!.FullName}:{kernel.Name}(", StringComparison.Ordinal)), $"{kernel} is missing in:\n{found}");
        }

        var errors = listing.Where(m => m.StackInstructionsAndCallsInLoops.Count > 0)
            .Select(m => $"{m.Method}: a loop uses the stack or calls a method: {string.Join(" | ", m.StackInstructionsAndCallsInLoops)}\n{m.Text}")
            .ToArray();
        if (errors.Length > 0)
        {
            Assert.Fail(string.Join("\n", errors));
        }
    }
}
