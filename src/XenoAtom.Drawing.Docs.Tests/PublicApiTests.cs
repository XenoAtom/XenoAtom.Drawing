// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Reflection;
using PublicApiGenerator;

namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>The files in <c>api/</c> have what others can use of each package. So nobody changes it without seeing it, and a review reads the files.</summary>
[TestClass]
public sealed class PublicApiTests
{
    private const string Command = "XAD_API=write dotnet test XenoAtom.Drawing.Docs.Tests -c Release --filter PublicApi";

    private static readonly ApiGeneratorOptions s_options = new()
    {
        IncludeAssemblyAttributes = false,
    };

    public static IEnumerable<string> Packages =>
        ["XenoAtom.Drawing.Primitives", "XenoAtom.Drawing", "XenoAtom.Drawing.Metal", "XenoAtom.Drawing.Vulkan", "XenoAtom.Drawing.Text", "XenoAtom.Drawing.Text.Words", "XenoAtom.Drawing.Svg"];

    [TestMethod]
    [DynamicData(nameof(Packages))]
    public void Package_HasTheApiOfItsFile(string package)
    {
        var path = $"api/{package}.txt";
        var assembly = Assembly.Load(new AssemblyName(package));
        var actual = NormalizeLineEndings(assembly.GeneratePublicApi(s_options));
        if (Environment.GetEnvironmentVariable("XAD_API") == "write")
        {
            var fullPath = Path.Combine(Repository.Root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            File.WriteAllText(fullPath, actual);
            return;
        }

        var expected = Repository.Exists(path) ? NormalizeLineEndings(Repository.Read(path)) : "";
        if (expected != actual)
        {
            Assert.Fail($"""
                The public API of {package} is not the one in {path}:

                {GetDifference(expected, actual)}

                When you want this change, write the file again in the folder src, and commit it with the code:

                    {Command}
                """);
        }
    }

    /// <summary>No package is without a file, and no file without a package.</summary>
    [TestMethod]
    public void EachPackage_HasAFile()
    {
        var libraries = from path in Repository.GetFiles("src", "*.csproj")
                        let project = Repository.Read(path)
                        where project.Contains("Library.props", StringComparison.Ordinal) && !project.Contains("<PackAsTool>", StringComparison.Ordinal) && !project.Contains("<PackageType>", StringComparison.Ordinal)
                        select Path.GetFileNameWithoutExtension(path);
        CollectionAssert.AreEquivalent(libraries.ToArray(), Packages.ToArray());
        var apiFolder = Path.Combine(Repository.Root, "api");
        var files = Directory.Exists(apiFolder) ? Repository.GetFiles("api", "*.txt").ToArray() : [];
        CollectionAssert.AreEquivalent(Packages.Select(static package => $"api/{package}.txt").ToArray(), files);
    }

    private static string NormalizeLineEndings(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n') + "\n";

    private static string GetDifference(string expected, string actual)
    {
        const int Limit = 60;
        var before = expected.Split('\n');
        var after = actual.Split('\n');
        var removed = before.Except(after).Select(static line => $"- {line}");
        var added = after.Except(before).Select(static line => $"+ {line}");
        var lines = removed.Concat(added).ToArray();
        return string.Join('\n', lines.Take(Limit)) + (lines.Length > Limit ? $"\n… and {lines.Length - Limit} more lines" : "");
    }
}
