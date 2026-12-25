using System.Buffers.Binary;
using System.Text;

namespace XenoAtom.Drawing.Tests.Colors;

/// <summary>Writes small ICC profiles, so that the tests need no file with a license of somebody else.</summary>
internal static class IccBuilder
{
    // The primaries as ICC profiles have them, for a white of D50. The numbers are those that Bruce Lindbloom publishes.
    public static readonly double[][] SrgbColors = [[0.4360747, 0.2225045, 0.0139322], [0.3850649, 0.7168786, 0.0971045], [0.1430804, 0.0606169, 0.7141733]];
    public static readonly double[][] AdobeColors = [[0.6097559, 0.3111242, 0.0194811], [0.2052401, 0.6256560, 0.0608902], [0.1492240, 0.0632197, 0.7448387]];

    // From the profile that Apple ships.
    public static readonly double[][] DisplayP3Colors = [[0.51512, 0.24120, -0.00105], [0.29198, 0.69225, 0.04189], [0.15710, 0.06657, 0.78407]];

    /// <summary>A profile with a matrix and the same curve for all colors.</summary>
    public static byte[] CreateRgb(string name, double[][] colors, byte[] curve) => Create("RGB ", "XYZ ",
        ("desc", Text(name)), ("rXYZ", Color(colors[0])), ("gXYZ", Color(colors[1])), ("bXYZ", Color(colors[2])), ("rTRC", curve), ("gTRC", curve), ("bTRC", curve));

    public static byte[] CreateGray(string name, byte[] curve) => Create("GRAY", "XYZ ", ("desc", Text(name)), ("kTRC", curve));

    public static byte[] Create(string colors, string connection, params (string Name, byte[] Content)[] tags)
    {
        var header = new byte[132 + tags.Length * 12];
        header[8] = 4;
        Encoding.ASCII.GetBytes("mntr" + colors + connection).CopyTo(header, 12);
        Encoding.ASCII.GetBytes("acsp").CopyTo(header, 36);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(128), tags.Length);
        var result = new List<byte>(header);
        for (var i = 0; i < tags.Length; i++)
        {
            var entry = new byte[12];
            Encoding.ASCII.GetBytes(tags[i].Name).CopyTo(entry, 0);
            BinaryPrimitives.WriteInt32BigEndian(entry.AsSpan(4), result.Count);
            BinaryPrimitives.WriteInt32BigEndian(entry.AsSpan(8), tags[i].Content.Length);
            for (var j = 0; j < entry.Length; j++)
            {
                result[132 + i * 12 + j] = entry[j];
            }
            result.AddRange(tags[i].Content);
            result.AddRange(new byte[-tags[i].Content.Length & 3]);
        }
        var profile = result.ToArray();
        BinaryPrimitives.WriteInt32BigEndian(profile, profile.Length);
        return profile;
    }

    public static byte[] Curve(params ushort[] values)
        => [.. "curv\0\0\0\0"u8, .. BigEndian(values.Length), .. values.SelectMany(value => new[] { (byte)(value >> 8), (byte)value })];

    public static byte[] Parametric(int kind, params double[] values) => [.. "para\0\0\0\0"u8, 0, (byte)kind, 0, 0, .. values.SelectMany(Fixed)];

    public static byte[] Color(params double[] values) => [.. "XYZ \0\0\0\0"u8, .. values.SelectMany(Fixed)];

    // Version 2 of the format.
    public static byte[] Text(string text) => [.. "desc\0\0\0\0"u8, .. BigEndian(text.Length + 1), .. Encoding.ASCII.GetBytes(text), 0];

    // Version 4: texts in several languages.
    public static byte[] Texts(params (string Language, string Text)[] texts)
    {
        List<byte> result = [.. "mluc\0\0\0\0"u8, .. BigEndian(texts.Length), .. BigEndian(12)];
        var start = 16 + texts.Length * 12;
        foreach (var (language, text) in texts)
        {
            result.AddRange([.. Encoding.ASCII.GetBytes(language), .. BigEndian(text.Length * 2), .. BigEndian(start)]);
            start += text.Length * 2;
        }
        result.AddRange(texts.SelectMany(text => Encoding.BigEndianUnicode.GetBytes(text.Text)));
        return [.. result];
    }

    private static byte[] Fixed(double value) => BigEndian((int)Math.Round(value * 65536));

    private static byte[] BigEndian(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
}
