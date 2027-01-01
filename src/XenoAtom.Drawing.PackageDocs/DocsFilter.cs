// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace XenoAtom.Drawing.PackageDocs;

/// <summary>
/// Takes out of the XML docs of an assembly what others cannot use. The compiler writes each comment into the file, also that of an internal member. An IDE
/// does not show it, but an agent that searches in the file finds it, and writes code that does not compile.
/// </summary>
public sealed class DocsFilter
{
    private readonly Compilation _compilation;
    private readonly Dictionary<string, ISymbol> _symbols = [];
    private readonly Dictionary<string, bool> _visible = [];

    /// <summary>Initializes a new instance of the <see cref="DocsFilter"/> class.</summary>
    /// <param name="assembly">The assembly. Not a reference assembly: that has no internal members.</param>
    /// <param name="references">All that the assembly needs.</param>
    public DocsFilter(MetadataReference assembly, IEnumerable<MetadataReference> references)
    {
        // Without the option the compiler leaves out what is private, and this could not tell it from a mistake.
        _compilation = CSharpCompilation.Create("Docs", references: references.Prepend(assembly), options: new(OutputKind.DynamicallyLinkedLibrary, metadataImportOptions: MetadataImportOptions.All));
        AddMembers(((IAssemblySymbol)_compilation.GetAssemblyOrModuleSymbol(assembly)!).GlobalNamespace);
    }

    /// <summary>Removes the comments of what others cannot use.</summary>
    /// <param name="docs">The file of the compiler, loaded with its white space.</param>
    public void RemoveHidden(XDocument docs)
    {
        foreach (var member in GetMembers(docs).Where(member => !IsVisible(GetId(member))).ToArray())
        {
            if (member.PreviousNode is XText space)
            {
                space.Remove();
            }

            member.Remove();
        }
    }

    /// <summary>Finds what is wrong in a file for others: a comment of something that they cannot use, and a comment that gets its text or a name from there.</summary>
    /// <param name="docs">The file.</param>
    /// <returns>A sentence for each.</returns>
    public IEnumerable<string> FindProblems(XDocument docs)
    {
        foreach (var member in GetMembers(docs))
        {
            var id = GetId(member);
            if (!IsVisible(id))
            {
                yield return $"{id} is in the docs, and others cannot use it.";
                continue;
            }

            foreach (var element in member.Descendants())
            {
                if ((string?)element.Attribute("cref") is { } target)
                {
                    if (!IsVisible(target))
                    {
                        yield return $"The comment of {id} has <{element.Name} cref=\"{target}\"/>, and others cannot use that.";
                    }
                }
                else if (element.Name == "inheritdoc" && !CanInherit(_symbols[id]))
                {
                    yield return $"The comment of {id} is <inheritdoc/>, and there is nothing that others can see to inherit from.";
                }
            }
        }
    }

    private static IEnumerable<XElement> GetMembers(XDocument docs) => docs.Root!.Elements("members").Elements("member");

    private static string GetId(XElement member) => (string)member.Attribute("name")!;

    private void AddMembers(INamespaceOrTypeSymbol around)
    {
        foreach (var member in around.GetMembers())
        {
            if (member is not INamespaceSymbol && member.GetDocumentationCommentId() is { } id)
            {
                _symbols[id] = member;
            }

            if (member is INamespaceOrTypeSymbol inner)
            {
                AddMembers(inner);
            }
        }
    }

    private bool IsVisible(string id)
    {
        if (!_visible.TryGetValue(id, out var isVisible))
        {
            var symbol = _symbols.GetValueOrDefault(id) ?? DocumentationCommentId.GetFirstSymbolForDeclarationId(id, _compilation);
            _visible.Add(id, isVisible = symbol is not null && PublicSymbols.IsVisible(symbol));
        }

        return isVisible;
    }

    private static bool CanInherit(ISymbol symbol)
    {
        ISymbol? overridden = symbol switch
        {
            IMethodSymbol method => method.OverriddenMethod,
            IPropertySymbol property => property.OverriddenProperty,
            IEventSymbol changed => changed.OverriddenEvent,
            _ => null,
        };
        return symbol switch
        {
            _ when overridden is not null => PublicSymbols.IsVisible(overridden),

            // The generator of System.Text.Json writes it for constructors, where it never has a text.
            IMethodSymbol { MethodKind: MethodKind.Constructor } => true,
            INamedTypeSymbol { BaseType: { SpecialType: SpecialType.None } baseType } => PublicSymbols.IsVisible(baseType),
            INamedTypeSymbol type => type.Interfaces.Any(PublicSymbols.IsVisible),
            _ => symbol.ContainingType.AllInterfaces.Where(PublicSymbols.IsVisible).SelectMany(static type => type.GetMembers())
                .Any(member => SymbolEqualityComparer.Default.Equals(symbol.ContainingType.FindImplementationForInterfaceMember(member), symbol)),
        };
    }
}
