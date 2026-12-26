using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>Compiles the examples against the libraries.</summary>
internal static class CodeCompiler
{
    // What a new project of a reader has, and the four packages
    private const string Usings = """
        using System;
        using System.Collections.Generic;
        using System.IO;
        using System.Linq;
        using System.Threading;
        using System.Threading.Tasks;
        using XenoAtom.Drawing;
        using XenoAtom.Drawing.Text;
        using XenoAtom.Drawing.Vulkan;
        using XenoAtom.Graphics;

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
        var trees = examples.Select(static (example, i) => CSharpSyntaxTree.ParseText(GetProgram(example, i), path: $"{i}.cs"));
        return from diagnostic in CSharpCompilation.Create("Docs", trees, s_references, s_options).GetDiagnostics()
               where diagnostic.Severity >= DiagnosticSeverity.Warning
               let place = diagnostic.Location.GetMappedLineSpan()
               orderby place.Path, place.StartLinePosition
               select $"{place.Path}:{place.StartLinePosition.Line + 1}: {diagnostic.Id}: {diagnostic.GetMessage()}";
    }

    /// <summary>Puts the statements of an example into a method, its methods beside that, and its types beside the class.</summary>
    private static string GetProgram(CodeExample example, int index)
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

        // A block that begins with its own usings is a complete program
        var usings = root.Usings.Count == 0 ? Usings : $"{Usings[..Usings.IndexOf("using XenoAtom", StringComparison.Ordinal)]}\n#line {example.Line} \"{example.File}\"\n{root.Usings.ToFullString()}";
        return $$"""
            {{usings}}
            #line {{example.Line}} "{{example.File}}"
            namespace Docs.Example{{index}}
            {
                abstract class Code : global::{{typeof(Surroundings).FullName}}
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
