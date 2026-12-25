using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using XenoAtom.Drawing.MachineCode;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>
/// Reads the machine code of the callers in XenoAtom.Drawing.Primitives.MachineCode: values stay in registers, and nothing that should be
/// inlined is called. The loops of the kernels in the library do neither. A new caller or kernel is tested without a change here.
/// </summary>
[TestClass]
public sealed class MachineCodeTests
{
    [TestMethod]
    public void Values_StayInRegisters() => Check([], ("DOTNET_TieredCompilation", "0"));

    [TestMethod]
    public void Values_StayInRegisters_InTheHighestTier() => Check(["tiered"]);

    [TestMethod]
    [ArchitectureCondition(TestArchitectures.X64, IgnoreMessage = "Only x64 has AVX.")]
    public void Values_StayInRegisters_WithoutAvx() => Check([], ("DOTNET_TieredCompilation", "0"), ("DOTNET_EnableAVX", "0"));

    [TestMethod]
    public void Kernels_StayInRegisters() => CheckKernels();

    [TestMethod]
    [ArchitectureCondition(TestArchitectures.X64, IgnoreMessage = "Only x64 has AVX.")]
    public void Kernels_StayInRegisters_WithoutAvx() => CheckKernels(("DOTNET_EnableAVX", "0"));

    [TestMethod]
    public void StackAndCalls_AreFoundInLoops()
    {
        const string Listing = """
            ; Assembly listing for method Kernels:Sum(byref,nuint):double (FullOpts)
            G_M000_IG01:                ;; offset=0x0000
                   sub      rsp, 40
            G_M000_IG02:                ;; offset=0x0004
                   vmovups  xmm0, xmmword ptr [rsp+0x20]
                   jmp      SHORT G_M000_IG04
            G_M000_IG03:                ;; offset=0x000C
                   vaddpd   xmm0, xmm0, xmmword ptr [rsp+0x10]
                   sub      eax, dword ptr [rbp+4*rdi]
                   call     [Kernels:Add()]
            G_M000_IG04:                ;; offset=0x001C
                   dec      rcx
                   jne      SHORT G_M000_IG03
                   vmovups  xmmword ptr [rsp+0x20], xmm0
            G_M000_IG05:                ;; offset=0x0028
                   add      rsp, 40
                   ret
            """;
        const string InLoop = "vaddpd xmm0, xmm0, xmmword ptr [rsp+0x10]";
        const string Table = "sub eax, dword ptr [rbp+4*rdi]";
        const string Call = "call [Kernels:Add()]";

        var code = Parse(Listing);
        Assert.IsTrue(code.HasLoop);
        CollectionAssert.AreEqual(new[] { InLoop, Call }, code.StackInstructionsAndCallsInLoops);
        Assert.HasCount(3, code.StackInstructions);

        // With a frame pointer, rbp is the stack too.
        code = Parse(Listing.Replace("sub      rsp, 40", "lea      rbp, [rsp+0x20]"));
        CollectionAssert.AreEqual(new[] { InLoop, Table, Call }, code.StackInstructionsAndCallsInLoops);

        code = Parse(Listing.Replace("jne      SHORT G_M000_IG03", "jne      SHORT G_M000_IG05"));
        Assert.IsFalse(code.HasLoop);
        Assert.IsEmpty(code.StackInstructionsAndCallsInLoops);
        Assert.HasCount(3, code.StackInstructions);

        static Testing.MachineCode Parse(string listing) => Testing.MachineCode.Parse(listing, Architecture.X64, isWindows: true).Single();
    }

    private static void Check(string[] arguments, params (string, string)[] environment)
    {
        var program = typeof(Program).Assembly;
        var listing = Testing.MachineCode.Run(program.Location, arguments, "*Callers:*", environment);

        // The last listing of a method is the one of its highest tier.
        var code = listing.Where(m => m.IsOptimized).GroupBy(m => Name(m.Method)).ToDictionary(g => g.Key, g => g.Last());
        var errors = new StringBuilder();
        var callers = Program.Callers.ToArray();
        Assert.IsGreaterThan(50, callers.Length);
        foreach (var caller in callers)
        {
            var name = $"{caller.DeclaringType!.FullName}:{caller.Name}";
            if (!code.TryGetValue(name, out var machineCode))
            {
                errors.AppendLine($"{name}: its optimized code is missing. Found: {string.Join(", ", listing.Where(m => Name(m.Method) == name).Select(m => m.Tier))}");
                continue;
            }

            var limit = caller.GetCustomAttribute<StackLimitAttribute>();
            var (maxStack, maxCalls) = (GetStackLimit(limit), limit?.Calls ?? 0);
            if (machineCode.StackInstructions.Count > maxStack || machineCode.Calls.Count > maxCalls)
            {
                errors.AppendLine($"{name}: {machineCode.StackInstructions.Count} instructions use the stack (at most {maxStack}), {machineCode.Calls.Count} call a method (at most {maxCalls}).");
                errors.AppendLine(machineCode.Text);
            }
        }

        if (errors.Length > 0)
        {
            Assert.Fail(errors.ToString());
        }
    }

    // Without tiers only: with a profile, the JIT moves rare code behind the loops, and what is inside of one is no longer easy to tell.
    private static void CheckKernels(params (string, string)[] environment)
    {
        var listing = Testing.MachineCode.Run(typeof(Program).Assembly.Location, [], "*Kernels:*", [("DOTNET_TieredCompilation", "0"), .. environment]);
        var kernels = Program.Kernels.ToArray();
        var found = string.Join("\n", listing);
        Assert.HasCount(kernels.Length, listing, found);
        Assert.IsTrue(listing.TrueForAll(m => m.IsOptimized), found);
        // The transformations to double and to float, each for a translation, a scale and all others, the bounds, and both ways for colors.
        Assert.IsGreaterThanOrEqualTo(9, listing.Count(m => m.HasLoop), found);

        var errors = listing.Where(m => m.StackInstructionsAndCallsInLoops.Count > 0)
            .Select(m => $"{m.Method}: a loop uses the stack or calls a method: {string.Join(" | ", m.StackInstructionsAndCallsInLoops)}\n{m.Text}")
            .ToArray();
        if (errors.Length > 0)
        {
            Assert.Fail(string.Join("\n", errors));
        }
    }

    // XenoAtom.Drawing.MachineCode.PointCallers:PointF64Move(byref,byref) without the parameters.
    private static string Name(string method) => method[..method.IndexOf('(')];

    private static int GetStackLimit(StackLimitAttribute? limit) => limit switch
    {
        null => 0,
        _ when RuntimeInformation.ProcessArchitecture == Architecture.Arm64 => limit.Arm64,
        _ => OperatingSystem.IsWindows() ? limit.WindowsX64 : limit.UnixX64,
    };
}
