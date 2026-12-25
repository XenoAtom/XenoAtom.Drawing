using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using XenoAtom.Drawing.MachineCode;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>
/// Reads the machine code of the callers in XenoAtom.Drawing.Primitives.MachineCode: values stay in registers, and nothing that should be
/// inlined is called. A new caller there is tested without a change here.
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

    // XenoAtom.Drawing.MachineCode.PointCallers:PointF64Move(byref,byref) without the parameters.
    private static string Name(string method) => method[..method.IndexOf('(')];

    private static int GetStackLimit(StackLimitAttribute? limit) => limit switch
    {
        null => 0,
        _ when RuntimeInformation.ProcessArchitecture == Architecture.Arm64 => limit.Arm64,
        _ => OperatingSystem.IsWindows() ? limit.WindowsX64 : limit.UnixX64,
    };
}
