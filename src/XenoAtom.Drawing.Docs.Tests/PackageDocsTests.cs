// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using XenoAtom.Drawing.PackageDocs;

namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>The XML docs in the packages have only what others can use, and no comment there gets its text or a name from something else.</summary>
[TestClass]
public sealed class PackageDocsTests
{
    private static readonly string[] s_references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);

    [TestMethod]
    [DynamicData(nameof(PublicApiTests.Packages), typeof(PublicApiTests))]
    public void Package_HasNoCommentOfWhatOthersCannotUse(string package)
    {
        var path = s_references.Single(path => Path.GetFileNameWithoutExtension(path) == package);
        var filter = new DocsFilter(MetadataReference.CreateFromFile(path), from other in s_references where other != path select MetadataReference.CreateFromFile(other));
        var docs = XDocument.Load(Path.ChangeExtension(path, ".xml"), LoadOptions.PreserveWhitespace);
        filter.RemoveHidden(docs);
        var problems = filter.FindProblems(docs).ToArray();
        Assert.IsEmpty(problems, string.Join('\n', problems));
        Assert.AreNotEqual(0, docs.Descendants("member").Count());
    }

    [TestMethod]
    public void Filter_KeepsWhatOthersCanUse()
    {
        var (filter, docs) = Compile("""
            /// <summary>1</summary>
            public class Open
            {
                /// <summary>2</summary>
                protected Open() { }
                /// <summary>3</summary>
                protected void Protected() { }
                /// <summary>4</summary>
                protected internal int ProtectedInternal { get; set; }
                /// <summary>-</summary>
                private protected void PrivateProtected() { }
                /// <summary>-</summary>
                internal void Internal() { }
                /// <summary>-</summary>
                private int _private;
                /// <summary>5</summary>
                protected class Nested
                {
                    /// <summary>6</summary>
                    public void Public() { }
                }
                /// <summary>-</summary>
                internal class Hidden
                {
                    /// <summary>-</summary>
                    public void Public() { }
                }
            }
            /// <summary>7</summary>
            public class Closed
            {
                /// <summary>-</summary>
                internal Closed() { }
                /// <summary>-</summary>
                protected void Protected() { }
                /// <summary>-</summary>
                protected class Nested
                {
                    /// <summary>-</summary>
                    public void Public() { }
                }
            }
            /// <summary>-</summary>
            internal interface IHidden
            {
                /// <summary>-</summary>
                void Do();
            }
            /// <summary>8</summary>
            public sealed class Explicit : IHidden
            {
                /// <summary>-</summary>
                void IHidden.Do() { }
            }
            /// <summary>9</summary>
            public static class Extensions
            {
                extension<T>(T self) where T : Open
                {
                    /// <summary>10</summary>
                    public T Grow(System.Func<T, int[]> by) => self;
                    /// <summary>-</summary>
                    internal T Shrink() => self;
                }
            }
            """);
        filter.RemoveHidden(docs);
        var kept = docs.Descendants("summary").Select(static summary => summary.Value).Distinct().Order(Comparer<string>.Create(static (a, b) => int.Parse(a) - int.Parse(b)));
        Assert.AreEqual("1 2 3 4 5 6 7 8 9 10", string.Join(' ', kept));
        Assert.IsEmpty(filter.FindProblems(docs));
    }

    [TestMethod]
    public void Problems_AreCommentsThatNeedWhatIsHidden()
    {
        var (filter, docs) = Compile("""
            /// <summary>Has <see cref="Hidden"/>, <see cref="Shown"/> and <see cref="string.Length"/>.</summary>
            public class Shown : IHidden, System.IDisposable
            {
                /// <summary>A number.</summary>
                internal int Hidden { get; }
                /// <inheritdoc cref="Hidden"/>
                public int Other { get; }
                /// <inheritdoc/>
                public void Do() { }
                /// <inheritdoc/>
                public void Dispose() { }
                /// <inheritdoc/>
                public override string ToString() => "";
                /// <inheritdoc/>
                public void Alone() { }
            }
            /// <summary>Does it.</summary>
            internal interface IHidden
            {
                /// <summary>Does it.</summary>
                void Do();
            }
            """);
        Assert.Contains("M:IHidden.Do is in the docs, and others cannot use it.", filter.FindProblems(docs));
        filter.RemoveHidden(docs);
        CollectionAssert.AreEquivalent(
            new[]
            {
                "The comment of T:Shown has <see cref=\"P:Shown.Hidden\"/>, and others cannot use that.",
                "The comment of P:Shown.Other has <inheritdoc cref=\"P:Shown.Hidden\"/>, and others cannot use that.",
                "The comment of M:Shown.Do is <inheritdoc/>, and there is nothing that others can see to inherit from.",
                "The comment of M:Shown.Alone is <inheritdoc/>, and there is nothing that others can see to inherit from.",
            },
            filter.FindProblems(docs).ToArray());
    }

    private static (DocsFilter Filter, XDocument Docs) Compile(string source)
    {
        MetadataReference[] references = [.. s_references.Select(static path => MetadataReference.CreateFromFile(path))];
        var compilation = CSharpCompilation.Create("Shown", [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(documentationMode: DocumentationMode.Diagnose))], references, new(OutputKind.DynamicallyLinkedLibrary));
        using var assembly = new MemoryStream();
        using var docs = new MemoryStream();
        var result = compilation.Emit(assembly, xmlDocumentationStream: docs);
        Assert.IsTrue(result.Success, string.Join('\n', result.Diagnostics));
        docs.Position = 0;
        return (new DocsFilter(MetadataReference.CreateFromImage(assembly.ToArray()), references), XDocument.Load(docs, LoadOptions.PreserveWhitespace));
    }
}
