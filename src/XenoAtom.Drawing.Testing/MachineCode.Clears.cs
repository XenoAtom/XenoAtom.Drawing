using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace XenoAtom.Drawing.Testing;

public sealed partial class MachineCode
{
    /// <summary>
    /// Finds the code for ARM64 that clears a field through an address that the garbage collector does not know. <c>FieldHelper.Clear</c> says what is wrong
    /// with it, and is the other way to clear such a field.
    /// </summary>
    /// <returns>The size and the offset of each field.</returns>
    public List<string> FindClearsWithHiddenAddress()
    {
        // add x3, x19, #888 | movi v16.16b, #0 | stp q16, q16, [x3] | stp q16, q16, [x3, #0x20]
        // An offset that is too large for the first instruction is in one before it, mov x3, #0x9C48 | add x3, x19, x3, or is a multiple of 4096:
        // add x3, x19, #1, LSL #12
        var places = new List<string>();
        var code = Text.Split('\n').Select(line => SpacesRegex().Replace(line, " ").Trim()).Where(line => line.Length > 0).ToArray();
        for (var i = 1; i < code.Length; i++)
        {
            if (Arm64AddRegex().Match(code[i]) is not { Success: true } add)
            {
                continue;
            }
            var address = add.Groups["address"].Value;
            var number = add.Groups["offset"];
            if (!number.Success && Arm64NumberRegex().Match(code[i - 1]) is { Success: true } move && move.Groups["address"].Value == address)
            {
                number = move.Groups["offset"];
            }
            if (!number.Success)
            {
                continue;
            }

            var next = i + 1;
            var zero = "xzr";
            if (next < code.Length && Arm64ZeroRegex().Match(code[next]) is { Success: true } vector)
            {
                zero = $"q{vector.Groups["register"].Value}";
                next++;
            }
            var (offset, size) = (ReadNumber(number.Value) << (add.Groups["shift"].Success ? 12 : 0), 0);
            for (; next < code.Length && Arm64StoreRegex().Match(code[next]) is { Success: true } store && store.Groups["address"].Value == address; next++)
            {
                var values = store.Groups["value"].Captures;
                if (!values.All(value => value.Value == zero || value.Value is "xzr" or "wzr"))
                {
                    break;
                }
                var place = store.Groups["offset"].Success ? ReadNumber(store.Groups["offset"].Value) : 0;
                var width = store.Groups["part"].Value switch { "b" => 1, "h" => 2, _ => 0 };
                size = Math.Max(size, place + values.Sum(value => width > 0 ? width : value.Value[0] switch { 'q' => 16, 'x' => 8, _ => 4 }));
            }

            if (size > 0 && NeedsAddress(offset, size))
            {
                places.Add(string.Create(CultureInfo.InvariantCulture, $"{size} bytes at {offset}"));
            }
        }
        return places;
    }

    // The JIT only hides the address when one of its stores does not reach its place from the start of the object. Other addresses come from a reference in
    // the code, which the collector knows. This plans the stores as InitBlockUnrollHelper of codegenarmarch.cpp in .NET 11 does.
    private static bool NeedsAddress(int offset, int size)
    {
        var (place, end, aligned) = (offset, offset + size, (offset + 7) & ~7);
        var hasZerosBefore = end - aligned >= 16;
        if (hasZerosBefore)
        {
            // What is not aligned, and then two times 8 bytes at once
            place = aligned + ((end - aligned) & ~15);
            if (place - 16 > 504 || (offset != aligned && !IsInReach(offset, GetWidth(aligned - offset))))
            {
                return true;
            }
        }
        for (; end - place >= 8; place += 8)
        {
            if (!IsInReach(place, 8))
            {
                return true;
            }
            hasZerosBefore = true;
        }
        if (!hasZerosBefore)
        {
            var width = 1 << BitOperations.Log2((uint)size);
            if (!IsInReach(place, width))
            {
                return true;
            }
            place += width;
        }

        // The last store can begin in the zeros before it.
        return place < end && !IsInReach(end - GetWidth(end - place), GetWidth(end - place));

        static int GetWidth(int count) => (int)BitOperations.RoundUpToPowerOf2((uint)count);

        static bool IsInReach(int place, int width) => place <= 255 || (place % width == 0 && place / width <= 4095);
    }

    private static int ReadNumber(string text)
        => text.StartsWith("0x", StringComparison.Ordinal) ? int.Parse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) : int.Parse(text, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^add (?<address>x\d+), x\d+, (#(?<offset>\w+)(?<shift>, LSL #12)?|\k<address>)$")]
    private static partial Regex Arm64AddRegex();

    [GeneratedRegex(@"^movz? (?<address>x\d+), #(?<offset>\w+)$")]
    private static partial Regex Arm64NumberRegex();

    [GeneratedRegex(@"^movi v(?<register>\d+)\.\w+, #(0x)?0+$")]
    private static partial Regex Arm64ZeroRegex();

    [GeneratedRegex(@"^(stp|stu?r(?<part>[bh])?) ((?<value>[qxw](\d+|zr)), )+\[(?<address>x\d+)(, #(?<offset>\w+))?\]$")]
    private static partial Regex Arm64StoreRegex();
}
