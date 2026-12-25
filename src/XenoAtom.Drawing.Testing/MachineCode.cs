using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace XenoAtom.Drawing.Testing;

/// <summary>
/// The machine code of one method, as the JIT printed it, and what it does with the stack.
/// </summary>
public sealed partial class MachineCode
{
    private MachineCode(string method, string tier, Architecture architecture, bool isWindows, string text)
    {
        Method = method;
        Tier = tier;
        Text = text;
        Read(architecture, isWindows);
    }

    /// <summary>Gets the name of the method with its type and its parameters, as the JIT writes it.</summary>
    public string Method { get; }

    /// <summary>Gets the tier, such as <c>Tier1</c>, <c>FullOpts</c> or <c>Tier0</c>.</summary>
    public string Tier { get; }

    /// <summary>Gets whether the JIT used all its optimizations, for the whole method.</summary>
    public bool IsOptimized => Tier is "Tier1" or "FullOpts";

    /// <summary>Gets the listing.</summary>
    public string Text { get; }

    /// <summary>Gets the number of instructions, without the ones that save and restore registers.</summary>
    public int InstructionCount { get; private set; }

    /// <summary>
    /// Gets the instructions that read or write a value on the stack, or take the address of one. Those that only save and restore
    /// registers for the caller are not in the list.
    /// </summary>
    public List<string> StackInstructions { get; } = [];

    /// <summary>
    /// Gets the instructions that call another method. The JIT for x64 writes its name in three ways: <c>call [Type:Method()]</c>, and where the
    /// address of the method is too far away for the instruction, <c>call [rax]Type:Method()</c> or <c>call rax ; Type:Method()</c>.
    /// </summary>
    public List<string> Calls { get; } = [];

    /// <summary>Gets whether the method has a loop.</summary>
    public bool HasLoop { get; private set; }

    /// <summary>
    /// Gets those of <see cref="StackInstructions"/> and <see cref="Calls"/> that are inside of a loop: between the target of a jump
    /// backwards and the jump. No part of a loop is missed, but code that the JIT has put between its parts counts too.
    /// </summary>
    public List<string> StackInstructionsAndCallsInLoops { get; } = [];

    /// <summary>
    /// Reads all listings of a file written with <c>DOTNET_JitStdOutFile</c>.
    /// </summary>
    /// <param name="listing">The content of the file.</param>
    /// <param name="architecture">The architecture the code is for.</param>
    /// <param name="isWindows">Whether the code follows the calling convention of Windows.</param>
    /// <returns>The methods, in the order in which they were compiled.</returns>
    public static List<MachineCode> Parse(string listing, Architecture architecture, bool isWindows)
    {
        var methods = new List<MachineCode>();
        var headers = HeaderRegex().Matches(listing);
        for (var i = 0; i < headers.Count; i++)
        {
            var start = headers[i].Index;
            var end = i + 1 < headers.Count ? headers[i + 1].Index : listing.Length;
            methods.Add(new(headers[i].Groups["method"].Value, headers[i].Groups["tier"].Value, architecture, isWindows, listing[start..end].TrimEnd()));
        }
        return methods;
    }

    /// <summary>
    /// Runs a .NET program with a JIT that prints the code of some of its methods.
    /// </summary>
    /// <param name="assemblyPath">The path of the assembly of the program.</param>
    /// <param name="arguments">The arguments of the program.</param>
    /// <param name="methods">The methods to print, in the syntax of <c>DOTNET_JitDisasm</c>.</param>
    /// <param name="environment">Other settings, such as <c>DOTNET_EnableAVX2</c>.</param>
    /// <returns>The code of the methods, one entry for each time the JIT compiled one.</returns>
    /// <exception cref="InvalidOperationException">The program failed, or the JIT printed no method.</exception>
    public static List<MachineCode> Run(string assemblyPath, string[] arguments, string methods, params (string Name, string Value)[] environment)
    {
        var file = Path.GetTempFileName();
        try
        {
            var start = new ProcessStartInfo("dotnet") { RedirectStandardError = true, RedirectStandardOutput = true };
            start.ArgumentList.Add(assemblyPath);
            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }
            start.Environment["DOTNET_JitDisasm"] = methods;
            start.Environment["DOTNET_JitStdOutFile"] = file;
            // Count calls from the first one, and compile at once: the highest tier then comes in milliseconds.
            start.Environment["DOTNET_TC_CallCountingDelayMs"] = "0";
            start.Environment["DOTNET_TC_BackgroundWorkerTimeoutMs"] = "0";
            // A loop that is replaced while it runs is compiled by its own thread, at the same time as other methods in the background, and
            // both would mix what they print.
            start.Environment["DOTNET_TC_OnStackReplacement"] = "0";
            foreach (var (name, value) in environment)
            {
                start.Environment[name] = value;
            }

            using var process = Process.Start(start)!;
            var error = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"{Path.GetFileName(assemblyPath)} ended with the code {process.ExitCode}.\n{output}\n{error.Result}");
            }

            var listing = File.ReadAllText(file);
            var code = Parse(listing, RuntimeInformation.ProcessArchitecture, OperatingSystem.IsWindows());
            return code.Count > 0 ? code : throw new InvalidOperationException($"The listing has no method. Its {listing.Length} characters begin with:\n{string.Join('\n', listing.Split('\n').Take(20))}");
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>
    /// Calls methods until the JIT has compiled all of them for the highest tier. A program that prints machine code calls it.
    /// </summary>
    /// <param name="calls">The calls, one for each method.</param>
    public static void CompileForHighestTier(IReadOnlyCollection<Action> calls)
    {
        // The first tier is compiled by this thread, the others by one in the background. The first one has to be complete before the
        // others start: two threads would mix what they print.
        foreach (var call in calls)
        {
            call();
            WaitForCompiler(TimeSpan.FromMilliseconds(2));
        }

        // Each pass brings a method to its next tier. When a pass gives nothing new, there is none. The pause is long, because the thread
        // in the background can be late on a machine with much work.
        long count;
        do
        {
            count = JitInfo.GetCompiledMethodCount();
            foreach (var call in calls)
            {
                for (var i = 0; i < 40; i++)
                {
                    call();
                }
            }
            WaitForCompiler(TimeSpan.FromMilliseconds(200));
        }
        while (count != JitInfo.GetCompiledMethodCount());
    }

    // Waits until nothing was compiled for some time.
    private static void WaitForCompiler(TimeSpan pause)
    {
        long count;
        do
        {
            count = JitInfo.GetCompiledMethodCount();
            Thread.Sleep(pause);
        }
        while (count != JitInfo.GetCompiledMethodCount());
    }

    /// <inheritdoc />
    public override string ToString() => $"{Method} ({Tier})";

    private void Read(Architecture architecture, bool isWindows)
    {
        // The JIT writes the code in groups, each with a label: the first one is the prologue, and a group that ends with a return is an
        // epilogue. Splitting gives the text before the first label, then a label and its code, and so on.
        var groups = GroupRegex().Split(Text);
        var code = new List<(string Instruction, bool IsFrame)>();
        var labels = new Dictionary<string, int>();
        for (var i = 1; i + 1 < groups.Length; i += 2)
        {
            var instructions = new List<string>();
            foreach (var line in groups[i + 1].Split('\n').Skip(1))
            {
                // Behind a semicolon is a comment, except for a call through a register: there it is the name of the method.
                var text = SpacesRegex().Replace(line, " ").Trim();
                if (!X64CallRegex().IsMatch(text))
                {
                    text = text.Split(';')[0].TrimEnd();
                }
                if (text.Length > 0 && !DataRegex().IsMatch(text) && !text.StartsWith("align", StringComparison.Ordinal))
                {
                    instructions.Add(text);
                }
            }

            var isPrologue = i == 1;
            var isEpilogue = instructions.Count > 0 && instructions[^1].StartsWith("ret", StringComparison.Ordinal);
            labels.Add(groups[i], code.Count);
            code.AddRange(instructions.Select(instruction => (instruction, (isPrologue || isEpilogue) && IsSaveOrRestore(instruction, architecture, isWindows))));
        }

        var isInLoop = new bool[code.Count];
        for (var i = 0; i < code.Count; i++)
        {
            if (LabelRegex().Match(code[i].Instruction) is { Success: true } label && labels[label.Value] <= i)
            {
                HasLoop = true;
                isInLoop.AsSpan(labels[label.Value]..(i + 1)).Fill(true);
            }
        }

        // Without a frame pointer, rbp is a register as any other one.
        var hasFramePointer = code.Any(c => X64FramePointerRegex().IsMatch(c.Instruction));
        var stackRegex = architecture != Architecture.X64 ? Arm64StackRegex() : hasFramePointer ? X64StackOrFrameRegex() : X64StackRegex();
        var callRegex = architecture != Architecture.X64 ? Arm64CallRegex() : X64CallRegex();
        for (var i = 0; i < code.Count; i++)
        {
            var (instruction, isFrame) = code[i];
            if (isFrame)
            {
                continue;
            }

            InstructionCount++;
            var usesStack = stackRegex.IsMatch(instruction);
            var isCall = callRegex.IsMatch(instruction);
            if (usesStack)
            {
                StackInstructions.Add(instruction);
            }

            if (isCall)
            {
                Calls.Add(instruction);
            }

            if (isInLoop[i] && (usesStack || isCall))
            {
                StackInstructionsAndCallsInLoops.Add(instruction);
            }
        }
    }

    private static bool IsSaveOrRestore(string instruction, Architecture architecture, bool isWindows)
    {
        if (architecture == Architecture.X64)
        {
            // push rbx | pop rbx | sub rsp, 32 | lea rbp, [rsp+0x20] | mov rbp, rsp | ret | vmovaps xmmword ptr [rsp+0x20], xmm6
            return X64FrameRegex().IsMatch(instruction) || (isWindows && X64WindowsSavedVectorRegex().IsMatch(instruction));
        }

        // stp fp, lr, [sp, #-0x20]! | mov fp, sp | sub sp, sp, #32 | stp d8, d9, [sp, #0x10] | ldr x19, [sp, #0x18] | ret lr
        return Arm64FrameRegex().IsMatch(instruction);
    }

    [GeneratedRegex(@"^; Assembly listing for method (?<method>.+) \((?<tier>[^()]+)\)\r?$", RegexOptions.Multiline)]
    private static partial Regex HeaderRegex();

    [GeneratedRegex(@"^(G_M\d+_IG\d+):", RegexOptions.Multiline)]
    private static partial Regex GroupRegex();

    [GeneratedRegex(@"G_M\d+_IG\d+")]
    private static partial Regex LabelRegex();

    [GeneratedRegex(@"^RWD\d+|^d[bdq]\s")]
    private static partial Regex DataRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpacesRegex();

    [GeneratedRegex(@"\[rsp")]
    private static partial Regex X64StackRegex();

    [GeneratedRegex(@"\[(rsp|rbp)")]
    private static partial Regex X64StackOrFrameRegex();

    [GeneratedRegex(@"^(lea rbp, \[rsp|mov rbp, rsp)")]
    private static partial Regex X64FramePointerRegex();

    // Another jump has a label, or a register: that is a switch.
    [GeneratedRegex(@"^(rex\.jmp|tail\.jmp|call|jmp (\[|[^\s:]+:))")]
    private static partial Regex X64CallRegex();

    [GeneratedRegex(@"^(push|pop|ret|vzeroupper|(sub|add) rsp, |lea rbp, \[rsp|lea rsp, \[rbp|mov rbp, rsp|mov rsp, rbp)")]
    private static partial Regex X64FrameRegex();

    [GeneratedRegex(@"^v?mov[au]ps (xmmword ptr \[(rsp|rbp)[^\]]*\], xmm([6-9]|1[0-5])|xmm([6-9]|1[0-5]), xmmword ptr \[(rsp|rbp)[^\]]*\])$")]
    private static partial Regex X64WindowsSavedVectorRegex();

    [GeneratedRegex(@"\[(sp|fp)|^add x\d+, (sp|fp), ")]
    private static partial Regex Arm64StackRegex();

    [GeneratedRegex(@"^(bl|blr|br) ")]
    private static partial Regex Arm64CallRegex();

    [GeneratedRegex(@"^(ret|(sub|add) sp, sp, |mov (fp, sp|sp, fp)|(stp|str|ldp|ldr) ((fp|lr|x(19|2[0-8])|d([89]|1[0-5]))(, )?){1,2}, ?\[sp)")]
    private static partial Regex Arm64FrameRegex();
}
