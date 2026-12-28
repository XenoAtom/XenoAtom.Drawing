namespace XenoAtom.Drawing.MachineCode;

/// <summary>
/// Allows a caller to have more instructions than <see cref="Default"/>. The limit of a caller is well above what it needs on any processor: it
/// finds a member that became several times as long, not one more instruction.
/// </summary>
/// <param name="count">The largest number of instructions.</param>
[AttributeUsage(AttributeTargets.Method)]
public sealed class InstructionLimitAttribute(int count) : Attribute
{
    /// <summary>The limit of a caller without this attribute.</summary>
    public const int Default = 45;

    /// <summary>Gets the largest number of instructions, without those that save and restore registers.</summary>
    public int Count { get; } = count;
}
