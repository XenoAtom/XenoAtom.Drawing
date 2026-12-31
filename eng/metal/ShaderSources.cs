// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;

namespace XenoAtom.Drawing.MetalShaderGenerator;

/// <summary>Tells whether the shaders for Metal are those of the current files in GLSL. The generator and a test compile this file.</summary>
internal static class ShaderSources
{
    /// <summary>Gets the SHA-256 of the names and the texts of all files, whatever their line endings are.</summary>
    /// <param name="folder">The folder of the files.</param>
    /// <returns>The hash in hexadecimal.</returns>
    public static string GetHash(string folder)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in Directory.GetFiles(folder).Order(StringComparer.Ordinal))
        {
            hash.AppendData(Encoding.UTF8.GetBytes($"{Path.GetFileName(file)}\n{File.ReadAllText(file).ReplaceLineEndings("\n")}\0"));
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }
}
