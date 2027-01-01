using System.Globalization;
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
        // An offset that is too large for the first instruction is in one before it: mov x3, #0x9C48 | add x3, x19, x3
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
            var (offset, size) = (ReadNumber(number.Value), 0);
            for (; next < code.Length && Arm64StoreRegex().Match(code[next]) is { Success: true } store && store.Groups["address"].Value == address; next++)
            {
                var values = store.Groups["value"].Captures;
                if (!values.All(value => value.Value == zero || value.Value is "xzr" or "wzr"))
                {
                    break;
                }
                var place = store.Groups["offset"].Success ? ReadNumber(store.Groups["offset"].Value) : 0;
                size = Math.Max(size, place + values.Sum(value => value.Value[0] switch { 'q' => 16, 'x' => 8, _ => 4 }));
            }

            // The JIT only hides the address when its stores do not reach all of the field from the start of the object: up to 504 for two times 8 bytes, and
            // up to 255 if the offset is no multiple of 8. Others come from a reference in the code, which the collector knows.
            if (size > 8 && (offset + size - 16 > 504 || (offset % 8 != 0 && offset + size - 8 > 255)))
            {
                places.Add(string.Create(CultureInfo.InvariantCulture, $"{size} bytes at {offset}"));
            }
        }
        return places;
    }

    private static int ReadNumber(string text)
        => text.StartsWith("0x", StringComparison.Ordinal) ? int.Parse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) : int.Parse(text, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^add (?<address>x\d+), x\d+, (#(?<offset>\w+)|\k<address>)$")]
    private static partial Regex Arm64AddRegex();

    [GeneratedRegex(@"^movz? (?<address>x\d+), #(?<offset>\w+)$")]
    private static partial Regex Arm64NumberRegex();

    [GeneratedRegex(@"^movi v(?<register>\d+)\.\w+, #(0x)?0+$")]
    private static partial Regex Arm64ZeroRegex();

    [GeneratedRegex(@"^(stp|stu?r) ((?<value>[qxw](\d+|zr)), )+\[(?<address>x\d+)(, #(?<offset>\w+))?\]$")]
    private static partial Regex Arm64StoreRegex();
}
