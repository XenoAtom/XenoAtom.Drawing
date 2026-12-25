using System.Security.Cryptography;

namespace XenoAtom.Drawing.Tests;

/// <summary>The files in the folder Files.</summary>
internal static class TestFiles
{
    public static string GetPath(params string[] names) => Path.Combine([AppContext.BaseDirectory, "Files", .. names]);

    public static byte[] Read(params string[] names) => File.ReadAllBytes(GetPath(names));

    public static string Hash(ReadOnlySpan<byte> data) => Convert.ToHexStringLower(SHA256.HashData(data));
}
