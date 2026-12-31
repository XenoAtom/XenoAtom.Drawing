// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Reflection;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Verifies that the GPU test suite is partitioned cleanly across Part1..Part6 so running all parts covers every test exactly once.</summary>
[TestClass]
[TestCategory("Part1")]
public sealed class TestPartitionTests
{
    internal static readonly string[] Parts = ["Part1", "Part2", "Part3", "Part4", "Part5", "Part6"];

    [TestMethod]
    public void AllTests_BelongToExactlyOnePart()
    {
        var partSet = new HashSet<string>(Parts, StringComparer.Ordinal);
        var counts = Parts.ToDictionary(static p => p, static _ => 0, StringComparer.Ordinal);
        var missing = new List<string>();
        var multiple = new List<string>();
        var unknown = new List<string>();

        foreach (var type in typeof(TestPartitionTests).Assembly.GetTypes())
        {
            if (type.GetCustomAttribute<TestClassAttribute>() is null)
            {
                continue;
            }

            var classCategories = GetCategories(type);
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (method.GetCustomAttribute<TestMethodAttribute>(inherit: true) is null)
                {
                    continue;
                }

                var categories = classCategories.Concat(GetCategories(method)).Distinct(StringComparer.Ordinal).ToArray();
                var assignedParts = categories.Where(partSet.Contains).ToArray();
                var badParts = categories.Where(c => c.StartsWith("Part", StringComparison.Ordinal) && !partSet.Contains(c)).ToArray();
                var fullName = $"{type.FullName}.{method.Name}";

                if (badParts.Length > 0)
                {
                    unknown.Add($"{fullName}: {string.Join(", ", badParts)}");
                }
                if (assignedParts.Length == 0)
                {
                    missing.Add(fullName);
                }
                else if (assignedParts.Length > 1)
                {
                    multiple.Add($"{fullName}: {string.Join(", ", assignedParts)}");
                }
                else
                {
                    counts[assignedParts[0]]++;
                }
            }
        }

        Assert.AreEqual(0, unknown.Count, $"Unknown Part* categories:\n{string.Join('\n', unknown)}");
        Assert.AreEqual(0, missing.Count, $"Tests missing a Part1..Part6 [TestCategory]:\n{string.Join('\n', missing)}");
        Assert.AreEqual(0, multiple.Count, $"Tests assigned to multiple parts:\n{string.Join('\n', multiple)}");
        foreach (var part in Parts)
        {
            Assert.IsGreaterThan(0, counts[part], $"{part} has no tests.");
        }
    }

    private static IEnumerable<string> GetCategories(MemberInfo member)
        => member.GetCustomAttributes<TestCategoryAttribute>(inherit: true).SelectMany(static attr => attr.TestCategories);
}
