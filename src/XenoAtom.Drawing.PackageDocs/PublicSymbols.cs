// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using Microsoft.CodeAnalysis;

namespace XenoAtom.Drawing.PackageDocs;

/// <summary>What others can use of an assembly.</summary>
public static class PublicSymbols
{
    /// <summary>Gets the types of a namespace or a type, with those in them, but without the blocks of extension members.</summary>
    /// <param name="around">The namespace or the type.</param>
    /// <returns>The types.</returns>
    public static IEnumerable<INamedTypeSymbol> GetTypes(INamespaceOrTypeSymbol around)
        => around.GetMembers().OfType<INamespaceOrTypeSymbol>().SelectMany(static member => member is INamedTypeSymbol type ? GetTypes(type).Prepend(type) : GetTypes(member)).Where(static type => !type.IsExtension);

    /// <summary>Gets whether code in another assembly can use a type or a member: it is public, or protected in a class that somebody else can derive from.</summary>
    /// <param name="symbol">The type or the member.</param>
    /// <returns><see langword="true"/> when it can be used.</returns>
    public static bool IsVisible(ISymbol symbol)
    {
        for (var current = symbol; current is not (null or INamespaceSymbol); current = current.ContainingType)
        {
            // Nobody derives from a class without a constructor, so what is protected there is for nobody
            if (current.DeclaredAccessibility is Accessibility.Protected or Accessibility.ProtectedOrInternal
                ? current.ContainingType is { IsSealed: true } or { TypeKind: TypeKind.Class, IsStatic: false } && !CanBeDerived(current.ContainingType)
                : current.DeclaredAccessibility != Accessibility.Public)
            {
                return false;
            }
        }

        return true;
    }

    private static bool CanBeDerived(INamedTypeSymbol type)
        => !type.IsSealed && (type.InstanceConstructors.Any(static constructor => constructor.DeclaredAccessibility is Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal) || HasOpenHeir(type));

    /// <summary>Gets whether another class of the package stands between this one and those of the callers, which then get its protected members too.</summary>
    private static bool HasOpenHeir(INamedTypeSymbol type)
        => type.ContainingAssembly is { } assembly && GetTypes(assembly.GlobalNamespace).Any(heir => SymbolEqualityComparer.Default.Equals(heir.BaseType?.OriginalDefinition, type.OriginalDefinition) && IsVisible(heir) && CanBeDerived(heir));
}
