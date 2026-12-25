// Writes the expected results of the shaping tests with the tool hb-shape. Run it with: dotnet run eng/fonts/shape.cs
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

var here = GetFolder();
var fonts = Path.Combine(here, "../../src/XenoAtom.Drawing.Testing/Fonts");
var results = new StringBuilder();
results.Append("# Written by eng/fonts/shape.cs from shaping-cases.txt. Each text is followed by its glyphs, as hb-shape gives them.\n");
results.Append($"# {Run("hb-shape", "--version").Split('\n')[0]}\n");
foreach (var line in File.ReadLines(Path.Combine(here, "shaping-cases.txt")))
{
    if (line.Length == 0 || line[0] == '#')
    {
        continue;
    }

    var fields = line.Split(';');
    var trimmed = fields.Select(field => field.Trim()).ToArray();
    // The spaces of a text count, but the one after the separator does not.
    var (before, text, after) = (GetCharacters(fields[6]), GetCharacters(fields[7]), GetCharacters(fields[8]));
    var path = Path.Combine(fonts, trimmed[0] + ".ttf");
    var unitsPerEm = int.Parse(Run("hb-info", "--show-upem", path).Split(':')[1], CultureInfo.InvariantCulture);
    List<string> arguments =
    [
        "--no-glyph-names", "--show-flags", $"--font-size={unitsPerEm * 64}",
        $"--direction={trimmed[1]}", $"--script={trimmed[2]}", $"--language={(trimmed[3].Length > 0 ? trimmed[3] : "und")}",
        $"--unicodes={text}",
    ];
    Add("--variations", trimmed[4]);
    Add("--features", trimmed[5]);
    Add("--unicodes-before", before);
    Add("--unicodes-after", after);
    if (before.Length == 0)
    {
        arguments.Add("--bot");
    }
    if (after.Length == 0)
    {
        arguments.Add("--eot");
    }
    arguments.Add(path);
    results.Append(line).Append('\n').Append(Run("hb-shape", [.. arguments]).Trim()).Append('\n');

    void Add(string option, string value)
    {
        if (value.Length > 0)
        {
            arguments.Add($"{option}={value}");
        }
    }
}
File.WriteAllText(Path.Combine(here, "../../src/XenoAtom.Drawing.Text.Tests/Shaping/ShapingResults.txt"), results.ToString());

static string GetCharacters(string field)
{
    var text = Regex.Replace(field.Length > 0 && field[0] == ' ' ? field[1..] : field, @"\\u\{([0-9A-F]+)\}",
        match => char.ConvertFromUtf32(int.Parse(match.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
    return string.Join(",", text.EnumerateRunes().Select(rune => rune.Value.ToString("X", CultureInfo.InvariantCulture)));
}

static string Run(string tool, params string[] arguments)
{
    using var process = Process.Start(new ProcessStartInfo(tool, arguments) { RedirectStandardOutput = true })!;
    var output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    return process.ExitCode == 0 ? output : throw new InvalidOperationException($"{tool} {string.Join(' ', arguments)} failed.");
}

static string GetFolder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
