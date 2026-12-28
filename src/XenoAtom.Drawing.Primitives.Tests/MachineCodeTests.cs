using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using XenoAtom.Drawing.MachineCode;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests;

/// <summary>
/// Reads the machine code of the callers in XenoAtom.Drawing.Primitives.MachineCode: values stay in registers, nothing that should be inlined
/// is called, and no member needs many more instructions than it has to. The loops of the kernels in the library also use registers only, and
/// call nothing. A new caller or kernel is tested without a change here. The code for paths calls nothing that is marked to be inlined, and only
/// small methods that are rare.
/// </summary>
[TestClass]
public sealed partial class MachineCodeTests
{
    [TestMethod]
    public void Values_StayInRegisters() => Check([], ("DOTNET_TieredCompilation", "0"));

    [TestMethod]
    public void Values_StayInRegisters_InTheHighestTier() => Check(["tiered"]);

    [TestMethod]
    [ArchitectureCondition(TestArchitectures.X64, IgnoreMessage = "Only x64 has AVX.")]
    public void Values_StayInRegisters_WithoutAvx() => Check([], ("DOTNET_TieredCompilation", "0"), ("DOTNET_EnableAVX", "0"));

    [TestMethod]
    [ArchitectureCondition(TestArchitectures.X64, IgnoreMessage = "Only x64 has AVX-512.")]
    public void Values_StayInRegisters_WithoutAvx512() => Check([], ("DOTNET_TieredCompilation", "0"), ("DOTNET_EnableAVX512", "0"));

    [TestMethod]
    public void Kernels_StayInRegisters() => CheckKernels();

    [TestMethod]
    [ArchitectureCondition(TestArchitectures.X64, IgnoreMessage = "Only x64 has AVX.")]
    public void Kernels_StayInRegisters_WithoutAvx() => CheckKernels(("DOTNET_EnableAVX", "0"));

    [TestMethod]
    [ArchitectureCondition(TestArchitectures.X64, IgnoreMessage = "Only x64 has AVX-512.")]
    public void Kernels_StayInRegisters_WithoutAvx512() => CheckKernels(("DOTNET_EnableAVX512", "0"));

    [TestMethod]
    public void Paths_CallNoSmallMethods() => CheckPaths();

    [TestMethod]
    [ArchitectureCondition(TestArchitectures.X64, IgnoreMessage = "Only x64 has AVX.")]
    public void Paths_CallNoSmallMethods_WithoutAvx() => CheckPaths(("DOTNET_EnableAVX", "0"));

    [TestMethod]
    [ArchitectureCondition(TestArchitectures.X64, IgnoreMessage = "Only x64 has AVX-512.")]
    public void Paths_CallNoSmallMethods_WithoutAvx512() => CheckPaths(("DOTNET_EnableAVX512", "0"));

    // When one address of a process is too far away for 32 bits, the runtime makes all later calls through a register. Whether that happens
    // depends on where the system puts the memory. This setting does it always.
    [TestMethod]
    [ArchitectureCondition(TestArchitectures.X64, IgnoreMessage = "Only x64 has two kinds of calls.")]
    public void Paths_CallNoSmallMethods_WithCallsThroughRegisters() => CheckPaths(("DOTNET_JitEnableOptionalRelocs", "0"));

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

    [TestMethod]
    [DataRow(Architecture.X64, "call     [XenoAtom.Drawing.PathStroker:Stroke[Sink](byref,double):bool]")]
    [DataRow(Architecture.X64, "call     [rax]XenoAtom.Drawing.PathStroker:Stroke[Sink](byref,double):bool")]
    [DataRow(Architecture.X64, "call     [r15+0x40]XenoAtom.Drawing.PathStroker:Stroke[Sink](byref,double):bool")]
    [DataRow(Architecture.X64, "call     rax ; XenoAtom.Drawing.PathStroker:Stroke[Sink](byref,double):bool")]
    [DataRow(Architecture.X64, "call     XenoAtom.Drawing.PathStroker:Stroke[Sink](byref,double):bool")]
    [DataRow(Architecture.X64, "tail.jmp [XenoAtom.Drawing.PathStroker:Stroke[Sink](byref,double):bool]")]
    [DataRow(Architecture.X64, "tail.jmp [rax]XenoAtom.Drawing.PathStroker:Stroke[Sink](byref,double):bool")]
    [DataRow(Architecture.X64, "jmp      XenoAtom.Drawing.PathStroker:Stroke[Sink](byref,double):bool")]
    [DataRow(Architecture.Arm64, "blr     x3      // code for XenoAtom.Drawing.PathStroker:Stroke[Sink](byref,double):bool")]
    [DataRow(Architecture.Arm64, "bl      XenoAtom.Drawing.PathStroker:Stroke[Sink](byref,double):bool")]
    public void Calls_HaveTheNameOfTheirMethod(Architecture architecture, string instruction)
    {
        var listing = $"""
            ; Assembly listing for method Kernels:Sum(byref,nuint):double (FullOpts)
            G_M000_IG01:                ;; offset=0x0000
                   nop
            G_M000_IG02:                ;; offset=0x0004
                   {instruction}
                   jmp      SHORT G_M000_IG02
            """;
        var code = Testing.MachineCode.Parse(listing, architecture, isWindows: true).Single();
        var match = LibraryMethodRegex().Match(code.Calls.Single());
        Assert.AreEqual("XenoAtom.Drawing.PathStroker", match.Groups["type"].Value);
        Assert.AreEqual("Stroke", match.Groups["method"].Value);
        Assert.AreEqual("byref,double", match.Groups["parameters"].Value);
        if (architecture == Architecture.X64)
        {
            Assert.HasCount(1, code.StackInstructionsAndCallsInLoops);
        }
    }

    [TestMethod]
    public void JumpsAndComments_AreNoCalls()
    {
        const string Listing = """
            ; Assembly listing for method Kernels:Sum(byref,nuint):double (FullOpts)
            G_M000_IG01:                ;; offset=0x0000
                   nop
            G_M000_IG02:                ;; offset=0x0004
                   mov      rax, 0xD1FFAB1E      ; code for XenoAtom.Drawing.PathStroker:Stroke(byref)
                   jmp      SHORT G_M000_IG03
                   jmp      G_M000_IG03
                   jmp      rax
            G_M000_IG03:                ;; offset=0x0014
                   ret
            """;
        var code = Testing.MachineCode.Parse(Listing, Architecture.X64, isWindows: true).Single();
        Assert.IsEmpty(code.Calls);
        Assert.AreEqual(5, code.InstructionCount);
    }

    // The IL code of a small method has at most this many bytes. It is the same on all platforms, unlike the machine code.
    private const int SmallMethodSize = 60;

    // The small methods that the code for paths may call, because they are rare. It is the same list for all platforms, and for NativeAOT, which
    // inlines less than the JIT: a platform where one of them is inlined is no error.
    private static readonly HashSet<string> s_smallPathCalls =
    [
        // Once for a path or a contour
        "DashWalker:FindIndex", "StrokeLists:Rent", "StrokeOutline:RemoveFirst", "StrokeOutline:get_CapLineCount", "StrokeView:IsHidden",
        "WindingCounter:EndContour",
        // When a stroke turns around, or comes back into the view
        "PointListExtensions:AddRange", "PointListExtensions:Repeat",
        // Once for a point of PathMeasure, where inlining them gave nothing
        "PathMeasure:GetCubic", "StrokeCurve:GetTangent",
        // Once for a command, when a path is built from a text
        "Arc:GetTangent", "GeometryPath:.ctor", "PathBuilder:.ctor", "PathBuilder:Build", "PathBuilder:CubicTo", "PathBuilder:LineTo", "PathBuilder:QuadraticTo",
        "PathBuilder:StartAgain", "PathBuilder:get_EndsWithMove", "PathBuilder:get_Points", "PathBuilder:get_Verbs", "SvgPathReader:FailTooLarge",
    ];

    // Without tiers, so without a profile, as NativeAOT, which cannot know that a small method is in a hot loop. A call for each line, curve or
    // dash took up to half of the time.
    private static void CheckPaths(params (string, string)[] environment)
        => CheckPaths(Testing.MachineCode.Run(typeof(Program).Assembly.Location, ["paths"], "XenoAtom.Drawing.*:*", [("DOTNET_TieredCompilation", "0"), .. environment]));

    private static void CheckPaths(List<Testing.MachineCode> listing)
    {
        var errors = new SortedSet<string>(StringComparer.Ordinal);
        var count = 0;
        foreach (var method in listing.Where(m => !m.Method.StartsWith("XenoAtom.Drawing.MachineCode.", StringComparison.Ordinal)))
        {
            Assert.IsTrue(method.IsOptimized, $"{method}");
            foreach (var call in method.Calls)
            {
                if (LibraryMethodRegex().Match(call) is not { Success: true } match || typeof(PointF64).Assembly.GetType(match.Groups["type"].Value) is not { } type)
                {
                    continue;
                }

                // The listing only says byref for many parameters. Their number is enough to tell most overloads apart.
                count++;
                var name = $"{type.Name}:{LocalFunctionRegex().Replace(match.Groups["method"].Value, "$1")}";
                var methods = type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly).OfType<MethodBase>()
                    .Where(m => m.Name == match.Groups["method"].Value && m.GetParameters().Length == CountParameters(match.Groups["parameters"].Value)).ToArray();
                Assert.IsNotEmpty(methods, call);
                if (methods.All(m => (m.MethodImplementationFlags & MethodImplAttributes.AggressiveInlining) != 0))
                {
                    errors.Add($"{name} is marked with AggressiveInlining, but {Name(method.Method)} calls it.");
                }
                else if (methods.All(IsSmall) && !s_smallPathCalls.Contains(name))
                {
                    errors.Add($"{name} is small ({methods.Max(GetSize)} bytes), but {Name(method.Method)} calls it. Mark it with AggressiveInlining, or if it is rare, with NoInlining.");
                }
            }
        }
        Assert.IsGreaterThan(100, count, $"""
            Too few calls have the name of a method in the library, so the JIT may write them in a new way. The listing has {listing.Count} methods with {listing.Sum(m => m.Calls.Count)} calls, such as:
            {string.Join('\n', listing.SelectMany(m => m.Calls).Distinct().Take(20))}
            It begins with:
            {string.Join('\n', listing[0].Text.Split('\n').Take(40))}
            """);

        if (errors.Count > 0)
        {
            Assert.Fail(string.Join("\n", errors));
        }

        static int GetSize(MethodBase method) => method.GetMethodBody()?.GetILAsByteArray()?.Length ?? 0;

        static bool IsSmall(MethodBase method) => (method.MethodImplementationFlags & MethodImplAttributes.NoInlining) == 0 && !method.Name.Contains("Throw") && GetSize(method) <= SmallMethodSize;

        // byref,System.ReadOnlySpan`1[double],System.ValueTuple`2[double,double] has three.
        static int CountParameters(string parameters)
        {
            var (count, depth) = (parameters.Length > 0 ? 1 : 0, 0);
            foreach (var c in parameters)
            {
                depth += c == '[' ? 1 : c == ']' ? -1 : 0;
                count += c == ',' && depth == 0 ? 1 : 0;
            }
            return count;
        }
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
        var withoutAvx = environment.Any(e => e is ("DOTNET_EnableAVX", "0"));
        foreach (var caller in callers)
        {
            var name = $"{caller.DeclaringType!.FullName}:{caller.Name}";
            if (!code.TryGetValue(name, out var machineCode))
            {
                errors.AppendLine($"{name}: its optimized code is missing. Found: {string.Join(", ", listing.Where(m => Name(m.Method) == name).Select(m => m.Tier))}");
                continue;
            }

            var limit = caller.GetCustomAttribute<StackLimitAttribute>();
            var (maxStack, maxCalls) = (GetStackLimit(limit, withoutAvx), limit?.Calls ?? 0);
            if (machineCode.StackInstructions.Count > maxStack || machineCode.Calls.Count > maxCalls)
            {
                errors.AppendLine($"{name}: {machineCode.StackInstructions.Count} instructions use the stack (at most {maxStack}), {machineCode.Calls.Count} call a method (at most {maxCalls}).");
                errors.AppendLine(machineCode.Text);
            }

            var maxInstructions = caller.GetCustomAttribute<InstructionLimitAttribute>()?.Count ?? InstructionLimitAttribute.Default;
            if (machineCode.InstructionCount > maxInstructions)
            {
                errors.AppendLine($"{name}: {machineCode.InstructionCount} instructions (at most {maxInstructions}).");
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

    // The test Calls_HaveTheNameOfTheirMethod has all forms of a call.
    [GeneratedRegex(@"^\S+ (\S+ (// code for|;) |\[r\w+(\+0x[0-9A-Fa-f]+)?\])?\[?(?<type>XenoAtom\.Drawing\.[\w.+]+):(?<method>[^\[(]+)(\[.*?\])?\((?<parameters>.*)\)")]
    private static partial Regex LibraryMethodRegex();

    // <EndClosed>g__RemoveFirst|52_0: the number changes with each new member of the type.
    [GeneratedRegex(@"^<.*>g__(\w+)\|.*$")]
    private static partial Regex LocalFunctionRegex();

    // XenoAtom.Drawing.MachineCode.PointCallers:PointF64Move(byref,byref) without the parameters.
    private static string Name(string method) => method[..method.IndexOf('(')];

    private static int GetStackLimit(StackLimitAttribute? limit, bool withoutAvx)
    {
        if (limit is null)
        {
            return 0;
        }
        if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
        {
            return limit.Arm64;
        }
        var baseLimit = OperatingSystem.IsWindows() ? limit.WindowsX64 : limit.UnixX64;
        return withoutAvx ? Math.Max(baseLimit, limit.X64WithoutAvx) : baseLimit;
    }
}
