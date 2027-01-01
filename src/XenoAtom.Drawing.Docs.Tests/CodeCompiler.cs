using System.Reflection;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>Compiles the examples against the libraries.</summary>
internal static class CodeCompiler
{
    // What a new project of a reader has
    private const string ImplicitUsings = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    // The packages, for a block without usings
    private const string Usings = """
        using XenoAtom.Drawing;
        using XenoAtom.Drawing.Svg;
        using XenoAtom.Drawing.Text;
        using XenoAtom.Drawing.Text.Words;
        using XenoAtom.Drawing.Vulkan;
        using XenoAtom.Graphics;

        """;

    // The same for Metal, whose package has types with the names of the one for Vulkan
    private const string MetalUsings = """
        using Pomme;
        using XenoAtom.Drawing;
        using XenoAtom.Drawing.Metal;
        using static Pomme.CoreGraphics;
        using static Pomme.CoreVideo;
        using static Pomme.Metal;

        """;

    private static readonly CSharpCompilationOptions s_options = new(
        OutputKind.DynamicallyLinkedLibrary,
        nullableContextOptions: NullableContextOptions.Enable,
        specificDiagnosticOptions:
        [
            // An example can end before it uses everything, and not each one waits for something
            new("CS0168", ReportDiagnostic.Suppress),
            new("CS0219", ReportDiagnostic.Suppress),
            new("CS1998", ReportDiagnostic.Suppress),
            new("CS8321", ReportDiagnostic.Suppress),
        ]);

    // All that this process can load: .NET, the libraries, and this assembly with the surroundings
    private static readonly MetadataReference[] s_references =
        [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(static path => MetadataReference.CreateFromFile(path))];

    /// <summary>Compiles examples, each one for itself, and returns the errors and the warnings with their places in the docs.</summary>
    public static IEnumerable<string> Compile(IEnumerable<CodeExample> examples)
    {
        var diagnostics = new List<Diagnostic>();
        var classes = new List<string>();
        foreach (var example in examples)
        {
            var source = $"#line {example.Line} \"{example.File}\"\n{example.Text}";
            var tree = CSharpSyntaxTree.ParseText(source);
            var root = tree.GetCompilationUnitRoot();
            if (root.Usings.Count > 0)
            {
                // With its own usings, it is a complete program, which is compiled as it is. One that only shows the usings has nothing to run
                diagnostics.AddRange(GetDiagnostics([source], root.Members.Count > 0 ? OutputKind.ConsoleApplication : OutputKind.DynamicallyLinkedLibrary));
                continue;
            }

            // A page can show a type before the statements that use it (CS8803), and a method with an access (CS0106)
            var errors = tree.GetDiagnostics().Where(static diagnostic => diagnostic.Id is not ("CS8803" or "CS0106")).ToArray();
            diagnostics.AddRange(errors);
            if (errors.Length == 0)
            {
                classes.Add(GetClass(example, classes.Count));
            }
        }
        diagnostics.AddRange(GetDiagnostics(classes, OutputKind.DynamicallyLinkedLibrary));

        return from diagnostic in diagnostics
               where diagnostic.Severity >= DiagnosticSeverity.Warning
               let place = diagnostic.Location.GetMappedLineSpan()
               orderby place.Path, place.StartLinePosition
               select $"{place.Path}:{place.StartLinePosition.Line + 1}: {diagnostic.Id}: {diagnostic.GetMessage()}";
    }

    /// <summary>Compiles statements into a method of a class that derives from another one, and creates an object of it.</summary>
    /// <typeparam name="T">The class, which has an abstract method <c>Run</c>. The statements can use what it has.</typeparam>
    public static T Create<T>(string statements)
        where T : Surroundings
    {
        var source = $$"""
            {{Usings}}
            public sealed class Example : global::{{typeof(T).FullName!.Replace('+', '.')}}
            {
                public override void Run()
                {
            {{statements}}
                }
            }
            """;
        using var stream = new MemoryStream();
        var result = CreateCompilation([source], OutputKind.DynamicallyLinkedLibrary).Emit(stream);
        Assert.IsTrue(result.Success, string.Join('\n', result.Diagnostics));
        return (T)Activator.CreateInstance(Assembly.Load(stream.ToArray()).GetType("Example")!)!;
    }

    private static IEnumerable<Diagnostic> GetDiagnostics(IEnumerable<string> sources, OutputKind kind) => CreateCompilation(sources, kind).GetDiagnostics();

    private static CSharpCompilation CreateCompilation(IEnumerable<string> sources, OutputKind kind)
        => CSharpCompilation.Create("Docs", sources.Prepend(ImplicitUsings).Select(static (source, i) => CSharpSyntaxTree.ParseText(source, path: $"{i}.cs")), s_references, s_options.WithOutputKind(kind));

    /// <summary>Puts the statements of an example into a method, its methods beside that, and its types beside the class.</summary>
    private static string GetClass(CodeExample example, int index)
    {
        var tree = CSharpSyntaxTree.ParseText(example.Text);
        var root = tree.GetCompilationUnitRoot();
        StringBuilder statements = new(), methods = new(), types = new();
        foreach (var member in root.Members)
        {
            var target = member switch
            {
                GlobalStatementSyntax { Statement: LocalFunctionStatementSyntax { Modifiers: [var first, ..] } } when IsAccess(first) => methods,
                GlobalStatementSyntax => statements,
                BaseTypeDeclarationSyntax or DelegateDeclarationSyntax => types,
                _ => methods,
            };
            var line = example.Line + tree.GetLineSpan(member.FullSpan).StartLinePosition.Line;
            target.Append($"\n#line {line} \"{example.File}\"\n{member.ToFullString()}");
        }

        return $$"""
            {{(example.IsForMetal ? MetalUsings : Usings)}}
            #line {{example.Line}} "{{example.File}}"
            namespace Docs.Example{{index}}
            {
                abstract class Code : global::{{(example.IsForMetal ? typeof(MetalSurroundings) : typeof(Surroundings)).FullName}}
                {
                    async Task Run()
                    {
            {{statements}}
            #line {{example.Line}} "{{example.File}}"
                    }
            {{methods}}
            #line {{example.Line}} "{{example.File}}"
                }
            {{types}}
            #line {{example.Line}} "{{example.File}}"
            }
            """;
    }

    private static bool IsAccess(SyntaxToken modifier) => modifier.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.ProtectedKeyword or SyntaxKind.PrivateKeyword or SyntaxKind.InternalKeyword;
}
