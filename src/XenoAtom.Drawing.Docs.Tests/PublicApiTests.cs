// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>The files in <c>api/</c> have what others can use of each package. So nobody changes it without seeing it, and a review reads the files.</summary>
[TestClass]
public sealed class PublicApiTests
{
    private const string Command = "XAD_API=write dotnet test XenoAtom.Drawing.Docs.Tests -c Release --filter PublicApi";

    private static readonly MetadataReference[] s_references =
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(static path => MetadataReference.CreateFromFile(path))];

    public static IEnumerable<string> Packages =>
        ["XenoAtom.Drawing.Primitives", "XenoAtom.Drawing", "XenoAtom.Drawing.Vulkan", "XenoAtom.Drawing.Text", "XenoAtom.Drawing.Text.Words", "XenoAtom.Drawing.Svg"];

    [TestMethod]
    [DynamicData(nameof(Packages))]
    public void Package_HasTheApiOfItsFile(string package)
    {
        var path = $"api/{package}.txt";
        var actual = ApiWriter.Write(CSharpCompilation.Create("Api", references: s_references), package);
        if (Environment.GetEnvironmentVariable("XAD_API") == "write")
        {
            var fullPath = Path.Combine(Repository.Root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            File.WriteAllText(fullPath, actual);
            return;
        }

        var expected = Repository.Exists(path) ? Repository.Read(path) : "";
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

    // The lines that only one of the two has, each below the type that it belongs to
    private static string GetDifference(string expected, string actual)
    {
        const int Limit = 60;
        var (before, after) = (GetLines(expected), GetLines(actual));
        var lines = before.Except(after).Select(static line => (line.Type, Text: $"- {line.Text}")).Concat(after.Except(before).Select(static line => (line.Type, Text: $"+ {line.Text}")))
            .GroupBy(static line => line.Type).SelectMany(static group => group.Select(static line => line.Text).Prepend($"  {group.Key}")).ToArray();
        return string.Join('\n', lines.Take(Limit)) + (lines.Length > Limit ? $"\n  … and {lines.Length - Limit} more lines" : "");

        static List<(string Type, string Text)> GetLines(string text)
        {
            var type = "";
            var lines = new List<(string, string)>();
            foreach (var line in text.Split('\n').Where(static line => line.Length > 0))
            {
                if (line[0] != ' ')
                {
                    type = line.Split(" : ")[0];
                }

                lines.Add((type, line));
            }

            return lines;
        }
    }
}
