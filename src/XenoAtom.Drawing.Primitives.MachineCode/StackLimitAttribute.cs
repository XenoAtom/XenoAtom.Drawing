namespace XenoAtom.Drawing.MachineCode;

/// <summary>
/// Allows a caller to use the stack or to call a method. A caller without this attribute may do neither.
/// </summary>
/// <param name="reason">Why it is needed.</param>
[AttributeUsage(AttributeTargets.Method)]
public sealed class StackLimitAttribute(string reason) : Attribute
{
    /// <summary>Gets why the stack is needed.</summary>
    public string Reason { get; } = reason;

    /// <summary>Gets the largest number of calls.</summary>
    public int Calls { get; init; }

    /// <summary>Gets the largest number of instructions that use the stack, for ARM64.</summary>
    public int Arm64 { get; init; }

    /// <summary>Gets the largest number of instructions that use the stack, for x64 with the convention of Linux and macOS.</summary>
    public int UnixX64 { get; init; }

    /// <summary>Gets the largest number of instructions that use the stack, for x64 with the convention of Windows.</summary>
    public int WindowsX64 { get; init; }

    /// <summary>Gets the largest number of instructions that use the stack on x64 when AVX is disabled, if larger than the default x64 limit.</summary>
    public int X64WithoutAvx { get; init; }
}
