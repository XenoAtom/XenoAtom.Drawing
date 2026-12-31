// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Visibility = Microsoft.CodeAnalysis.Accessibility;

namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>
/// Writes what others can use of an assembly as text that a person reads: short names, and nothing that follows from something else.
/// </summary>
internal sealed class ApiWriter
{
    private const int LineLength = 140;

    private const string Rules = """
        // doc/development.md, "The public API", says how this file is written. A test compares it with the code.
        //
        // record A(...)  The parameters are properties too, and the members that the compiler writes are there.
        // Not here:      what is public without the word "public", and an override that changes nothing for a caller.
        """;

    // What the compiler writes for itself
    private static readonly HashSet<string> s_hiddenAttributes =
    [
        "AsyncIteratorStateMachineAttribute", "AsyncStateMachineAttribute", "CompilerFeatureRequiredAttribute", "CompilerGeneratedAttribute", "DebuggerBrowsableAttribute",
        "DebuggerDisplayAttribute", "DebuggerStepThroughAttribute", "DebuggerTypeProxyAttribute", "DefaultMemberAttribute", "DynamicAttribute", "ExtensionAttribute",
        "GeneratedCodeAttribute", "IsByRefLikeAttribute", "IsReadOnlyAttribute", "IsUnmanagedAttribute", "IteratorStateMachineAttribute",
        "NullableAttribute", "NullableContextAttribute", "NullablePublicOnlyAttribute", "ParamCollectionAttribute",
        "RefSafetyRulesAttribute", "RequiredMemberAttribute", "RequiresLocationAttribute", "ScopedRefAttribute", "SkipLocalsInitAttribute", "StructLayoutAttribute",
        "TupleElementNamesAttribute", "UnconditionalSuppressMessageAttribute",
    ];

    private static readonly SymbolDisplayFormat s_format = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypes,
        genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
        memberOptions: SymbolDisplayMemberOptions.IncludeType | SymbolDisplayMemberOptions.IncludeRef | SymbolDisplayMemberOptions.IncludeConstantValue,
        parameterOptions: SymbolDisplayParameterOptions.IncludeType | SymbolDisplayParameterOptions.IncludeName | SymbolDisplayParameterOptions.IncludeParamsRefOut | SymbolDisplayParameterOptions.IncludeDefaultValue,
        miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers | SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier
            | SymbolDisplayMiscellaneousOptions.AllowDefaultLiteral);

    private readonly IAssemblySymbol _assembly;
    private readonly HashSet<string> _ambiguous;
    private readonly SortedDictionary<string, SortedSet<string>> _others = new(StringComparer.Ordinal);
    private readonly StringBuilder _text = new();

    private ApiWriter(IAssemblySymbol assembly, IEnumerable<IAssemblySymbol> neighbors)
    {
        _assembly = assembly;
        _ambiguous = neighbors.Append(assembly).SelectMany(static neighbor => GetTypes(neighbor.GlobalNamespace)).Where(static type => IsVisible(type) && type.ContainingType is null)
            .Select(static type => (type.Name, Namespace: type.ContainingNamespace.ToDisplayString())).Distinct()
            .GroupBy(static type => type.Name).Where(static group => group.Count() > 1).Select(static group => group.Key).ToHashSet();
    }

    /// <summary>Writes the API of an assembly.</summary>
    /// <param name="compilation">A compilation that references the assembly and all that it needs.</param>
    /// <param name="name">The name of the assembly.</param>
    /// <returns>The text, with <c>\n</c> at the end of each line.</returns>
    public static string Write(Compilation compilation, string name)
    {
        var assemblies = compilation.References.Select(compilation.GetAssemblyOrModuleSymbol).OfType<IAssemblySymbol>().ToArray();
        return new ApiWriter(assemblies.Single(assembly => assembly.Name == name), assemblies.Where(static assembly => assembly.Name.StartsWith("XenoAtom.", StringComparison.Ordinal))).Write();
    }

    private string Write()
    {
        var namespaces = GetTypes(_assembly.GlobalNamespace).Where(IsVisible).GroupBy(static type => type.ContainingNamespace.ToDisplayString()).OrderBy(static group => group.Key, StringComparer.Ordinal).ToArray();
        _others.Clear();

        foreach (var group in namespaces)
        {
            _text.Append(CultureInfo.InvariantCulture, $"\nnamespace {group.Key}\n");
            foreach (var type in group.OrderBy(static type => type.ToDisplayString(s_format), StringComparer.Ordinal))
            {
                WriteType(type);
            }
        }

        if (_others.Count > 0)
        {
            _text.Append("\n// Types of other packages in this API\n");
            foreach (var (package, types) in _others)
            {
                WriteWrapped($"//   {package}: ", types);
            }
        }

        return $"// What others can use of {_assembly.Name}\n//\n{Rules.ReplaceLineEndings("\n")}\n{_text}";
    }

    private void WriteType(INamedTypeSymbol type)
    {
        if (type.TypeKind == TypeKind.Delegate)
        {
            _text.Append(CultureInfo.InvariantCulture, $"\n{Attributes(type)}{Access(type)}delegate {Result(type.DelegateInvokeMethod!)} {Name(type)}{Signature(type.DelegateInvokeMethod!, type.TypeParameters)}\n");
            return;
        }

        if (type.TypeKind == TypeKind.Enum)
        {
            WriteEnum(type);
            return;
        }

        var recordParameters = GetRecordParameters(type);
        var members = type.GetMembers().Where(member => IsWritten(member, recordParameters)).ToArray();
        var blocks = type.GetTypeMembers().Where(static block => block.IsExtension).Select(static block => (Block: block, Members: block.GetMembers())).ToArray();
        if (type.IsStatic)
        {
            var implementations = blocks.SelectMany(static block => block.Members).OfType<IMethodSymbol>().Select(static method => method.AssociatedExtensionImplementation?.OriginalDefinition).OfType<ISymbol>().ToHashSet(SymbolEqualityComparer.Default);
            members = [.. members.Where(member => !implementations.Contains(member))];
            blocks = [.. blocks.Select(block => (block.Block, block.Members.RemoveAll(member => !IsWritten(member, null)))).Where(static block => block.Item2.Length > 0)];
            if (members.Length == 0 && blocks.Length == 0)
            {
                return;
            }
        }

        _text.Append(CultureInfo.InvariantCulture, $"\n{Attributes(type)}{Access(type)}{GetKind(type)} {Name(type)}");
        if (recordParameters is not null)
        {
            var parameters = recordParameters.Select(Parameter).ToArray();
            _text.Append(parameters.Sum(static parameter => parameter.Length + 2) <= LineLength - 40 ? $"({string.Join(", ", parameters)})" : $"(\n    {string.Join(",\n    ", parameters)})");
        }

        var bases = GetBases(type).ToArray();
        _text.Append(bases.Length > 0 ? $" : {string.Join(", ", bases)}" : "").Append(Constraints(type.TypeParameters));
        if (type is { TypeKind: TypeKind.Class, IsAbstract: false, IsStatic: false } && !type.InstanceConstructors.Any(IsVisible))
        {
            _text.Append(" // only the library creates one");
        }
        else if (type is { TypeKind: TypeKind.Class, IsAbstract: true, IsStatic: false } && !CanBeDerived(type))
        {
            _text.Append(" // only the library derives from it");
        }

        _text.Append('\n');
        WriteMembers(members, "  ");
        foreach (var (block, own) in blocks)
        {
            _text.Append(CultureInfo.InvariantCulture, $"  extension{TypeParameters(block.TypeParameters)}({Parameter(block.ExtensionParameter!)}){Constraints(block.TypeParameters)}\n");
            WriteMembers(own, "    ");
        }
    }

    private void WriteEnum(INamedTypeSymbol type)
    {
        var values = new List<string>();
        var expected = 0m;
        foreach (var field in type.GetMembers().OfType<IFieldSymbol>())
        {
            var value = Convert.ToDecimal(field.ConstantValue, CultureInfo.InvariantCulture);
            values.Add($"{Attributes(field)}{field.Name}{(value == expected ? "" : $" = {value.ToString(CultureInfo.InvariantCulture)}")}");
            expected = value + 1;
        }

        var head = $"{Attributes(type)}{Access(type)}enum {Name(type)}{(type.EnumUnderlyingType!.SpecialType == SpecialType.System_Int32 ? "" : $" : {Type(type.EnumUnderlyingType)}")}";
        var line = $"{head} {{ {string.Join(", ", values)} }}";
        _text.Append('\n').Append(line.Length <= LineLength ? line : $"{head}\n  {string.Join("\n  ", values)}").Append('\n');
    }

    private static string GetKind(INamedTypeSymbol type)
    {
        var record = type.IsRecord || (type.IsValueType && type.GetMembers("op_Equality").Any(IsGenerated)) ? "record " : "";
        return type.TypeKind switch
        {
            TypeKind.Interface => "interface",
            TypeKind.Struct => $"{(type.IsReadOnly ? "readonly " : "")}{(type.IsRefLikeType ? "ref " : "")}{record}struct",
            _ => $"{(type.IsStatic ? "static " : type.IsAbstract ? "abstract " : type.IsSealed ? "sealed " : "")}{(record.Length > 0 ? "record" : "class")}",
        };
    }

    private static IParameterSymbol[]? GetRecordParameters(INamedTypeSymbol type)
        => type.GetMembers("Deconstruct").OfType<IMethodSymbol>().FirstOrDefault(IsGenerated) is { } deconstruct
            ? type.InstanceConstructors.Where(IsVisible).FirstOrDefault(constructor => constructor.Parameters.Select(static parameter => (parameter.Name, parameter.Type.ToDisplayString()))
                .SequenceEqual(deconstruct.Parameters.Select(static parameter => (parameter.Name, parameter.Type.ToDisplayString()))))?.Parameters.ToArray()
            : null;

    private IEnumerable<string> GetBases(INamedTypeSymbol type)
    {
        if (type is { TypeKind: TypeKind.Class, BaseType: { SpecialType: not SpecialType.System_Object } baseType })
        {
            yield return Type(baseType);
        }

        var implied = (type.BaseType?.AllInterfaces ?? []).Concat(type.Interfaces.SelectMany(static contract => contract.AllInterfaces)).ToHashSet<ISymbol>(SymbolEqualityComparer.Default);
        var isRecord = GetKind(type).Contains("record", StringComparison.Ordinal);
        foreach (var contract in type.Interfaces.Where(contract => IsVisible(contract) && !implied.Contains(contract)))
        {
            if (!isRecord || contract is not { Name: "IEquatable", TypeArguments: [var argument] } || !SymbolEqualityComparer.Default.Equals(argument, type))
            {
                yield return Type(contract);
            }
        }
    }

    private bool IsWritten(ISymbol member, IParameterSymbol[]? recordParameters)
    {
        if (!IsVisible(member))
        {
            return false;
        }

        switch (member)
        {
            case INamedTypeSymbol:
                return false;
            case IMethodSymbol { MethodKind: MethodKind.Constructor } constructor:
                return !(constructor.ContainingType.IsValueType && constructor.Parameters.Length == 0 && constructor.IsImplicitlyDeclared)
                    && !(recordParameters is not null && constructor.Parameters.AsEnumerable().SequenceEqual(recordParameters, SymbolEqualityComparer.Default))
                    && !IsGenerated(constructor);
            case IMethodSymbol { MethodKind: not (MethodKind.Ordinary or MethodKind.UserDefinedOperator or MethodKind.Conversion) }:
                return false;
            case IMethodSymbol method:
                return !IsGenerated(method) && (method.OverriddenMethod is not { } overridden || IsNews(method, overridden, method.ReturnType, overridden.ReturnType));
            case IPropertySymbol property:
                return !(property.Name == "EqualityContract" && property.GetMethod is { } contract && IsGenerated(contract))
                    && !(recordParameters?.Any(parameter => parameter.Name == property.Name && IsPlainRecordProperty(property)) ?? false)
                    && (property.OverriddenProperty is not { } overriddenProperty || IsNews(property, overriddenProperty, property.Type, overriddenProperty.Type));
            case IEventSymbol routed:
                return routed.OverriddenEvent is null;
            default:
                return true;
        }

        bool IsNews(ISymbol member, ISymbol overridden, ITypeSymbol type, ITypeSymbol overriddenType)
        {
            if (member.IsSealed && !member.ContainingType.IsSealed || member.IsAbstract || !IsVisible(overridden) || !SymbolEqualityComparer.IncludeNullability.Equals(type, overriddenType))
            {
                return true;
            }
            if (Attributes(member) != Attributes(overridden))
            {
                return true;
            }
            if (member is IMethodSymbol method && overridden is IMethodSymbol overriddenMethod)
            {
                if (Attributes(method.GetReturnTypeAttributes(), "return: ") != Attributes(overriddenMethod.GetReturnTypeAttributes(), "return: ")
                    || Signature(method, method.TypeParameters) != Signature(overriddenMethod, overriddenMethod.TypeParameters))
                {
                    return true;
                }
            }
            else if (member is IPropertySymbol property && overridden is IPropertySymbol overriddenProperty && property.IsIndexer)
            {
                if (string.Join(", ", property.Parameters.Select(Parameter)) != string.Join(", ", overriddenProperty.Parameters.Select(Parameter)))
                {
                    return true;
                }
            }
            return false;
        }
    }

    private static bool IsPlainRecordProperty(IPropertySymbol property)
        => property.GetMethod is { } getter && IsGenerated(getter) && property.SetMethod is { } setter && IsVisible(setter)
            && setter.IsInitOnly == (property.ContainingType.IsReferenceType || property.ContainingType.IsReadOnly) && !property.GetAttributes().Any(static attribute => IsShown(attribute));

    private void WriteMembers(IEnumerable<ISymbol> members, string indent)
    {
        foreach (var (_, line) in members.Select(member => (Order: GetOrder(member), Line: Member(member))).OrderBy(static member => member.Order).ThenBy(static member => member.Line.Key, StringComparer.Ordinal))
        {
            _text.Append(indent).Append(line.Text).Append('\n');
        }
    }

    private static int GetOrder(ISymbol member) => member switch
    {
        IMethodSymbol { MethodKind: MethodKind.Constructor } => 0,
        IFieldSymbol => 1,
        IPropertySymbol => 2,
        IEventSymbol => 3,
        IMethodSymbol { MethodKind: MethodKind.Ordinary } => 4,
        _ => 5,
    };

    private (string Key, string Text) Member(ISymbol member)
    {
        var head = $"{Attributes(member)}{Access(member)}{Modifiers(member)}";
        switch (member)
        {
            case IMethodSymbol { MethodKind: MethodKind.Constructor } method:
                return (Signature(method, []), $"{head}{method.ContainingType.Name}{Signature(method, [])}");
            case IMethodSymbol { MethodKind: MethodKind.Conversion } method:
                return ($"{method.Name} {Result(method)}{Signature(method, [])}", $"{head}{(method.Name == "op_Implicit" ? "implicit" : "explicit")} operator {Result(method)}{Signature(method, [])}");
            case IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator } method:
                return ($"{method.Name}{Signature(method, [])}", $"{head}{Result(method)} operator {SyntaxFacts.GetText(SyntaxFacts.GetOperatorKind(method.Name))}{Signature(method, [])}");
            case IMethodSymbol method:
                var signature = $"{Escape(method.Name)}{TypeParameters(method.TypeParameters)}{Signature(method, method.TypeParameters)}";
                return (signature, $"{head}{Attributes(method.GetReturnTypeAttributes(), "return: ")}{Result(method)} {signature}");
            case IPropertySymbol property:
                var name = property.IsIndexer ? $"this[{string.Join(", ", property.Parameters.Select(Parameter))}]" : Escape(property.Name);
                var type = (property.RefKind switch { RefKind.Ref => "ref ", RefKind.RefReadOnly => "ref readonly ", _ => "" }) + Type(property.Type);
                return (name, $"{head}{type} {name} {{ {Accessor(property, property.GetMethod, "get")}{Accessor(property, property.SetMethod, property.SetMethod is { IsInitOnly: true } ? "init" : "set")}}}");
            case IEventSymbol routed:
                return (routed.Name, $"{head}event {Type(routed.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated))} {routed.Name}");
            default:
                return (member.Name, $"{head}{Text(member.ToDisplayParts(s_format))}");
        }
    }

    private static string Accessor(IPropertySymbol property, IMethodSymbol? accessor, string name)
        => accessor is null || !IsVisible(accessor) ? "" : $"{(accessor.DeclaredAccessibility == property.DeclaredAccessibility ? "" : Access(accessor))}{name}; ";

    private static string Access(ISymbol symbol) => symbol.DeclaredAccessibility is Visibility.Protected or Visibility.ProtectedOrInternal ? "protected " : "";

    private static string Modifiers(ISymbol member)
    {
        var isInInterface = member.ContainingType.TypeKind == TypeKind.Interface;
        var text = member switch
        {
            IFieldSymbol { IsConst: true } => "const ",
            IFieldSymbol field => $"{(field.IsStatic ? "static " : "")}{(field.IsRequired ? "required " : "")}{(field.IsReadOnly ? "readonly " : "")}",
            _ => member.IsStatic ? "static " : "",
        };
        text += (member as IPropertySymbol)?.IsRequired ?? false ? "required " : "";
        return text + member switch
        {
            { IsAbstract: true } when member.IsOverride => "abstract override ",
            { IsAbstract: true } => isInInterface && !member.IsStatic ? "" : "abstract ",
            { IsSealed: true, IsOverride: true } => "sealed override ",
            { IsOverride: true } => "override ",
            { IsVirtual: true } => "virtual ",
            _ => "",
        };
    }

    private string Result(IMethodSymbol method)
        => (method.RefKind switch { RefKind.Ref => "ref ", RefKind.RefReadOnly => "ref readonly ", _ => "" }) + Type(method.ReturnType);

    private string Signature(IMethodSymbol method, IEnumerable<ITypeParameterSymbol> typeParameters)
        => $"({string.Join(", ", method.Parameters.Select((parameter, index) => (index == 0 && method.IsExtensionMethod ? "this " : "") + Parameter(parameter)))}){Constraints(typeParameters)}";

    private string Parameter(IParameterSymbol parameter) => Attributes(parameter) + Text(parameter.ToDisplayParts(s_format));

    private string TypeParameters(IEnumerable<ITypeParameterSymbol> parameters)
        => parameters.Any() ? $"<{string.Join(", ", parameters.Select(parameter => Attributes(parameter) + parameter.Name))}>" : "";

    private string Constraints(IEnumerable<ITypeParameterSymbol> parameters)
    {
        var text = new StringBuilder();
        foreach (var parameter in parameters)
        {
            string?[] constraints =
            [
                parameter.HasUnmanagedTypeConstraint ? "unmanaged" : parameter.HasValueTypeConstraint ? "struct" : parameter.HasNotNullConstraint && parameter.ConstraintTypes.Length == 0 ? "notnull" : null,
                parameter.HasReferenceTypeConstraint ? parameter.ReferenceTypeConstraintNullableAnnotation == NullableAnnotation.Annotated ? "class?" : "class" : null,
                .. parameter.ConstraintTypes.Select(Type),
                parameter.HasConstructorConstraint ? "new()" : null,
                parameter.AllowsRefLikeType ? "allows ref struct" : null,
            ];
            if (constraints.Any(static constraint => constraint is not null))
            {
                text.Append(CultureInfo.InvariantCulture, $" where {parameter.Name} : {string.Join(", ", constraints.Where(static constraint => constraint is not null))}");
            }
        }

        return text.ToString();
    }

    private string Name(INamedTypeSymbol type)
        => $"{(type.ContainingType is { } around ? $"{Name(around)}." : "")}{type.Name}{(type.TypeParameters.Length > 0 ? $"<{string.Join(", ", type.TypeParameters.Select(static parameter => (parameter.Variance switch { VarianceKind.In => "in ", VarianceKind.Out => "out ", _ => "" }) + parameter.Name))}>" : "")}";

    private string Type(ITypeSymbol type) => Text(type.ToDisplayParts(s_format));

    private string Text(IEnumerable<SymbolDisplayPart> parts)
    {
        var text = new StringBuilder();
        foreach (var part in parts)
        {
            if (part.Symbol is INamedTypeSymbol { ContainingType: null } type && part.Kind != SymbolDisplayPartKind.Keyword)
            {
                var package = type.ContainingAssembly.Name;
                var isOurs = package.StartsWith("XenoAtom.", StringComparison.Ordinal);
                if (isOurs && _ambiguous.Contains(type.Name))
                {
                    text.Append(type.ContainingNamespace.ToDisplayString()).Append('.');
                }

                if (!SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, _assembly) && !package.StartsWith("System.", StringComparison.Ordinal) && package is not ("System" or "netstandard" or "mscorlib"))
                {
                    if (!_others.TryGetValue(package, out var types))
                    {
                        _others.Add(package, types = new SortedSet<string>(StringComparer.Ordinal));
                    }

                    types.Add(type.Name);
                }
            }

            text.Append(part.ToString());
        }

        return text.ToString();
    }

    private static string Escape(string name) => SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None ? name : $"@{name}";

    private void WriteWrapped(string head, IEnumerable<string> words)
    {
        var line = new StringBuilder(head);
        var isFirst = true;
        foreach (var word in words)
        {
            if (!isFirst)
            {
                line.Append(line.Length + word.Length + 2 > LineLength ? ",\n//     " : ", ");
                if (line.ToString().EndsWith("\n//     ", StringComparison.Ordinal))
                {
                    _text.Append(line.ToString(0, line.Length - "//     ".Length));
                    line.Clear().Append("//     ");
                }
            }

            isFirst = false;
            line.Append(word);
        }

        _text.Append(line).Append('\n');
    }

    private string Attributes(ISymbol symbol) => Attributes(symbol.GetAttributes(), "");

    private string Attributes(IEnumerable<AttributeData> attributes, string target)
        => string.Concat(attributes.Where(IsShown).Select(attribute => Attribute(attribute, target)).Order(StringComparer.Ordinal));

    private string Attribute(AttributeData attribute, string target)
    {
        var name = attribute.AttributeClass!.Name;
        var arguments = attribute.ConstructorArguments.Select(Constant).Concat(attribute.NamedArguments.Select(argument => $"{argument.Key} = {Constant(argument.Value)}")).ToArray();
        return $"[{target}{(name.EndsWith("Attribute", StringComparison.Ordinal) ? name[..^"Attribute".Length] : name)}{(arguments.Length > 0 ? $"({string.Join(", ", arguments)})" : "")}] ";
    }

    private string Constant(TypedConstant constant) => constant.Kind switch
    {
        TypedConstantKind.Array => $"[{string.Join(", ", constant.Values.Select(Constant))}]",
        TypedConstantKind.Type => $"typeof({(constant.Value is ITypeSymbol type ? Type(type) : "null")})",
        _ => constant.ToCSharpString() is var text && constant.Kind == TypedConstantKind.Enum ? string.Join(" | ", text.Split(" | ").Select(static part => string.Join('.', part.Split('.')[^2..]))) : text,
    };

    private static bool IsShown(AttributeData attribute)
        => attribute.AttributeClass is { } type && IsVisible(type) && !s_hiddenAttributes.Contains(type.Name);

    private static IEnumerable<INamedTypeSymbol> GetTypes(INamespaceOrTypeSymbol around)
        => around.GetMembers().OfType<INamespaceOrTypeSymbol>().SelectMany(static member => member is INamedTypeSymbol type ? GetTypes(type).Prepend(type) : GetTypes(member)).Where(static type => !type.IsExtension);

    private static bool IsGenerated(ISymbol member) => member.GetAttributes().Any(static attribute => attribute.AttributeClass?.Name == "CompilerGeneratedAttribute");

    private static bool IsVisible(ISymbol symbol)
    {
        for (var current = symbol; current is not (null or INamespaceSymbol); current = current.ContainingType)
        {
            if (current.DeclaredAccessibility is Visibility.Protected or Visibility.ProtectedOrInternal
                ? current.ContainingType is { IsSealed: true } or { TypeKind: TypeKind.Class, IsStatic: false } && !CanBeDerived(current.ContainingType)
                : current.DeclaredAccessibility != Visibility.Public)
            {
                return false;
            }
        }

        return true;
    }

    private static bool CanBeDerived(INamedTypeSymbol type)
        => !type.IsSealed && type.InstanceConstructors.Any(static constructor => constructor.DeclaredAccessibility is Visibility.Public or Visibility.Protected or Visibility.ProtectedOrInternal);
}
