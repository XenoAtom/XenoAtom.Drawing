// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Text;

namespace XenoAtom.Drawing.Svg;

/// <summary>The rules of all <c>style</c> elements, with simple selectors.</summary>
internal sealed class SvgStyleSheet
{
    /// <summary>Properties that change a picture in a browser, and that the reader does not know. All others that it does not know are ignored without a word.</summary>
    private static readonly HashSet<string> s_unknown =
    [
        "animation", "animation-name", "background", "background-image", "clip", "font-size-adjust", "font-variation-settings", "mask-border", "mask-image", "offset-path", "perspective", "rotate", "scale",
        "text-decoration-line", "text-overflow", "text-shadow", "text-transform", "translate", "white-space",
    ];

    // Names with `-webkit-` before them that all browsers know. They are the same properties
    private static readonly HashSet<string> s_prefixed = ["clip-path", "filter", "mask", "transform", "transform-origin"];

    // Classes that an element only has while somebody uses it. Without a mouse, it never has them.
    private static readonly HashSet<string> s_states = ["active", "focus", "focus-visible", "focus-within", "hover", "target", "visited"];

    /// <summary>What a rule costs, for each of its selectors: it is kept and sorted.</summary>
    private const int StepsOfRule = 128;

    private readonly SvgContext _context;
    private readonly List<Rule> _rules = [];

    public SvgStyleSheet(SvgElement root, SvgContext context)
    {
        _context = context;
        AddSheets(root);
        _rules = [.. _rules.OrderBy(static rule => rule.Specificity)]; // Rules with the same one keep their order
    }

    /// <summary>Gets what an element says itself about its properties: its attributes, the rules, and its attribute <c>style</c>.</summary>
    public IReadOnlyDictionary<string, SvgStyle.Declared> GetValues(SvgElement element) => element.Values ??= FindValues(element);

    private IReadOnlyDictionary<string, SvgStyle.Declared> FindValues(SvgElement element)
    {
        Dictionary<string, SvgStyle.Declared>? values = null;
        foreach (var (name, value) in element.Attributes)
        {
            if (SvgStyle.IsAttribute(name))
            {
                (values ??= [])[name] = new(SvgText.GetValue(value), null) { IsAttribute = true };
            }
        }

        List<Declaration>? important = null;
        _context.Spend(_rules.Count);
        foreach (var rule in _rules)
        {
            if (Matches(element, rule.Steps))
            {
                _context.Spend(8 * rule.Declarations.Count);
                foreach (var declaration in rule.Declarations)
                {
                    Set(declaration);
                }
            }
        }
        if (element.Find("style") is { } style)
        {
            foreach (var declaration in ParseDeclarations(RemoveComments(style), element.Line, isSheet: false))
            {
                Set(declaration);
            }
        }
        foreach (var (name, value, _) in important ?? [])
        {
            Add(name, value);
        }
        if (element.Name == "tspan")
        {
            values?.Remove("text-rendering"); // It is only for a whole text
        }
        return values ?? SvgStyle.NoValues;

        void Set(Declaration declaration)
        {
            Add(declaration.Name, declaration.Value);
            if (declaration.IsImportant)
            {
                (important ??= []).Add(declaration);
            }
        }

        void Add(string name, string value)
        {
            if (!SvgStyle.IsFor(element, name))
            {
                return;
            }
            values ??= [];
            var weaker = values.GetValueOrDefault(name) ?? (SvgStyle.IsSize(element, name) && element.Find(name) is { } attribute ? new(attribute, null) : null);
            values[name] = new(value, weaker);
        }
    }

    private void AddSheets(SvgElement element)
    {
        if (element is { IsSvg: true, Name: "style" })
        {
            var type = element["type"];
            if ((string.IsNullOrEmpty(type) || type.Equals("text/css", StringComparison.OrdinalIgnoreCase)) && IsForScreen(element["media"] ?? "", element.Line))
            {
                AddRules(RemoveComments(string.Concat(element.Nodes.OfType<string>())), element.Line);
            }
        }
        foreach (var node in element.Nodes)
        {
            if (node is SvgElement child)
            {
                AddSheets(child); // Not deeper than the reader of XML allows
            }
        }
    }

    // A list of media. Of the questions that CSS has for them, none is known.
    private bool IsForScreen(string media, int line)
    {
        var words = media.Split(',', StringSplitOptions.TrimEntries);
        if (media.Trim() == "" || Array.Exists(words, static word => word.Equals("all", StringComparison.OrdinalIgnoreCase) || word.Equals("screen", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }
        if (Array.Exists(words, static word => word.AsSpan().ContainsAny(' ', '(')))
        {
            _context.Omit($"a style sheet for '{media}'", line);
        }
        return false;
    }

    private void AddRules(string text, int line)
    {
        var rest = text.AsSpan();
        while (true)
        {
            rest = rest.TrimStart(SvgText.Spaces);
            var end = SvgText.IndexOfOutside(rest, '{', ';');
            if (end < 0)
            {
                return;
            }
            var selectors = rest[..end].TrimEnd(SvgText.Spaces);
            var isBlock = rest[end] == '{';
            rest = rest[(end + 1)..];
            if (selectors is ['@', ..])
            {
                var length = selectors[1..].IndexOfAny(SvgText.Spaces + "(\"'");
                var name = length < 0 ? selectors : selectors[..(length + 1)];
                if (name is not ("@charset" or "@namespace"))
                {
                    _context.Omit($"the rule '{name}' in a style sheet", line);
                }
                if (isBlock)
                {
                    rest = SkipBlock(rest);
                }
                continue;
            }
            if (!isBlock)
            {
                continue;
            }

            end = SvgText.IndexOfOutside(rest, '}');
            var block = end < 0 ? rest : rest[..end];
            rest = end < 0 ? default : rest[(end + 1)..];
            var declarations = ParseDeclarations(block, line, isSheet: true);
            for (var next = 0; next >= 0;)
            {
                next = SvgText.IndexOfOutside(selectors, ',');
                var selector = (next < 0 ? selectors : selectors[..next]).Trim(SvgText.Spaces);
                selectors = selectors[(next + 1)..];
                _context.Spend(StepsOfRule + 8 * selector.Length); // Its parts need more memory than its text
                if (TryParseSelector(selector, out var steps))
                {
                    _rules.Add(new(steps, (Count(steps, ConditionKind.Id), Count(steps, ConditionKind.Class) + Count(steps, ConditionKind.Attribute), Count(steps, ConditionKind.Type)), declarations));
                }
                else if (!IsState(selector))
                {
                    _context.Omit($"the selector '{selector}'", line);
                }
            }
        }
    }

    private static int Count(Step[] steps, ConditionKind kind) => steps.Sum(step => step.Conditions.Count(condition => condition.Kind == kind));

    private static ReadOnlySpan<char> SkipBlock(ReadOnlySpan<char> text)
    {
        var depth = 1;
        while (depth > 0)
        {
            var next = SvgText.IndexOfOutside(text, '{', '}');
            if (next < 0)
            {
                return default;
            }
            depth += text[next] == '{' ? 1 : -1;
            text = text[(next + 1)..];
        }
        return text;
    }

    private static string RemoveComments(string text)
    {
        if (!text.Contains("/*", StringComparison.Ordinal))
        {
            return text;
        }
        var builder = new StringBuilder();
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] is '"' or '\'')
            {
                i += SvgText.GetQuotedLength(text.AsSpan(i)) - 1;
            }
            else if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                builder.Append(text, start, i - start);
                var end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                start = end < 0 ? text.Length : end + 2;
                i = start - 1;
            }
        }
        return builder.Append(text, start, text.Length - start).ToString();
    }

    private List<Declaration> ParseDeclarations(ReadOnlySpan<char> text, int line, bool isSheet)
    {
        const string importantWord = "important", prefix = "-webkit-";
        var declarations = new List<Declaration>();
        for (var next = 0; next >= 0;)
        {
            next = SvgText.IndexOfOutside(text, ';');
            var part = next < 0 ? text : text[..next];
            text = text[(next + 1)..];
            _context.Spend(4);
            var colon = part.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }
            var name = part[..colon].Trim(SvgText.Spaces).ToString();
            name = SvgStyle.IsVariable(name) ? name : name.ToLowerInvariant();
            name = name.StartsWith(prefix, StringComparison.Ordinal) && s_prefixed.Contains(name[prefix.Length..]) ? name[prefix.Length..] : name;
            var value = part[(colon + 1)..].Trim(SvgText.Spaces);
            var isImportant = value.EndsWith(importantWord, StringComparison.OrdinalIgnoreCase) && value[..^importantWord.Length].TrimEnd(SvgText.Spaces) is [.., '!'];
            value = isImportant ? value[..value.LastIndexOf('!')].TrimEnd(SvgText.Spaces) : value;
            if (name == "marker")
            {
                var marker = SvgText.GetValue(value);
                declarations.AddRange([new("marker-start", marker, isImportant), new("marker-mid", marker, isImportant), new("marker-end", marker, isImportant)]);
            }
            else if (name == "font" && SvgVariables.IsIn(value.ToString()))
            {
                _context.Omit("the property 'font' with a variable", line);
            }
            else if (name == "font")
            {
                AddFont(value, isImportant, declarations);
            }
            else if ((isSheet || name == "transform-origin") && SvgStyle.NeedsUnit(name) && SvgText.ParseNumbers(value, out var isWhole) is { Length: > 0 } numbers && isWhole && Array.Exists(numbers, static number => number != 0))
            {
                // Browsers ignore it. Chromium and WebKit take it in the attribute `style`, so that is allowed
            }
            else if (SvgStyle.IsKnown(name))
            {
                // A variable can hold a name, whose letters count
                var word = SvgText.GetValue(value);
                declarations.Add(new(name, SvgStyle.IsVariable(name) && word is not ("initial" or "inherit" or "unset" or "revert" or "revert-layer") ? value.ToString() : word, isImportant));
            }
            else if (s_unknown.Contains(name) && value is not ("" or "none" or "normal" or "auto" or "initial" or "inherit"))
            {
                _context.Omit($"the property '{name}' in a style", line);
            }
        }
        return declarations;
    }

    // `font` is: words for the style, the weight and the width in any order, then the size with the height of the line, then the families.
    private static void AddFont(ReadOnlySpan<char> value, bool isImportant, List<Declaration> declarations)
    {
        if (SvgText.GetValue(value) is "initial" or "inherit" or "unset" or "revert" or "revert-layer")
        {
            var word = SvgText.GetValue(value);
            declarations.AddRange([new("font-style", word, isImportant), new("font-variant", word, isImportant), new("font-weight", word, isImportant), new("font-stretch", word, isImportant),
                new("font-size", word, isImportant), new("font-family", word, isImportant), new("font-kerning", word, isImportant)]);
            return;
        }
        var (style, variant, weight, width) = ("normal", "normal", "normal", "normal");
        while (true)
        {
            var end = value.IndexOfAny(SvgText.Spaces);
            if (end <= 0)
            {
                return; // It is no font, or one of the system
            }
            var word = SvgText.GetValue(value[..end]);
            value = value[end..].TrimStart(SvgText.Spaces);
            switch (word)
            {
                case "normal":
                    continue;
                case "small-caps":
                    variant = word;
                    continue;
                case "italic" or "oblique":
                    style = word;
                    continue;
                case "bold" or "bolder" or "lighter":
                    weight = word;
                    continue;
            }
            if (SvgText.TryParseNumber(word, out _))
            {
                weight = word;
                continue;
            }
            if (word.EndsWith("condensed", StringComparison.Ordinal) || word.EndsWith("expanded", StringComparison.Ordinal))
            {
                width = word;
                continue;
            }
            if (word.IndexOf('/') is > 0 and var slash)
            {
                word = word[..slash];
            }
            else if (value is ['/', ..])
            {
                value = value[1..].TrimStart(SvgText.Spaces);
                value = value.IndexOfAny(SvgText.Spaces) is > 0 and var space ? value[space..].TrimStart(SvgText.Spaces) : default;
            }
            if (value.IsEmpty)
            {
                return; // There has to be a family
            }
            declarations.AddRange([new("font-style", style, isImportant), new("font-variant", variant, isImportant), new("font-weight", weight, isImportant), new("font-stretch", width, isImportant),
                new("font-size", word, isImportant), new("font-family", value.ToString(), isImportant), new("font-kerning", "auto", isImportant)]);
            return;
        }
    }

    private static bool IsState(ReadOnlySpan<char> selector)
    {
        var colon = selector.LastIndexOf(':');
        return colon >= 0 && s_states.GetAlternateLookup<ReadOnlySpan<char>>().Contains(selector[(colon + 1)..]);
    }

    private static bool TryParseSelector(ReadOnlySpan<char> text, out Step[] steps)
    {
        var list = new List<Step>();
        steps = [];
        while (!text.IsEmpty)
        {
            var isChild = text[0] == '>';
            if (isChild && list.Count == 0)
            {
                return false;
            }
            text = isChild ? text[1..].TrimStart(SvgText.Spaces) : text;
            var conditions = new List<Condition>();
            if (text is ['*', ..])
            {
                text = text[1..];
                conditions.Add(new(ConditionKind.Any, "", null));
            }
            else if (ReadName(ref text) is { Length: > 0 } type)
            {
                conditions.Add(new(ConditionKind.Type, type, null));
            }
            while (text is ['#' or '.' or '[', ..])
            {
                var start = text[0];
                text = start == '[' ? text[1..].TrimStart(SvgText.Spaces) : text[1..];
                var name = ReadName(ref text);
                if (name == "")
                {
                    return false;
                }
                string? value = null;
                if (start == '[')
                {
                    var end = SvgText.IndexOfOutside(text, ']');
                    if (end < 0 || !TryParseCondition(text[..end].Trim(SvgText.Spaces), out value))
                    {
                        return false;
                    }
                    text = text[(end + 1)..];
                }
                conditions.Add(new(start switch { '#' => ConditionKind.Id, '.' => ConditionKind.Class, _ => ConditionKind.Attribute }, name, value));
            }
            if (conditions.Count == 0 || (!text.IsEmpty && !SvgText.Spaces.Contains(text[0]) && text[0] != '>'))
            {
                return false;
            }
            list.Add(new([.. conditions], isChild));
            text = text.TrimStart(SvgText.Spaces);
        }
        steps = [.. list];
        return steps.Length > 0;
    }

    /// <summary>Reads what comes after the name of an attribute: nothing, or <c>=</c> with a name or a text between quotes.</summary>
    private static bool TryParseCondition(ReadOnlySpan<char> text, out string? value)
    {
        value = null;
        if (text.IsEmpty)
        {
            return true;
        }
        if (text[0] != '=')
        {
            return false;
        }
        text = text[1..].TrimStart(SvgText.Spaces);
        if (text is ['"' or '\'', ..])
        {
            value = SvgText.GetQuotedLength(text) == text.Length && text.Length > 1 && text[^1] == text[0] ? text[1..^1].ToString() : null;
            return value is not null;
        }
        value = ReadName(ref text);
        return value != "" && text.IsEmpty;
    }

    private static string ReadName(ref ReadOnlySpan<char> text)
    {
        var length = 0;
        while (length < text.Length && (char.IsAsciiLetterOrDigit(text[length]) || text[length] is '-' or '_' or >= '\u0080'))
        {
            length++;
        }
        var name = text[..length].ToString();
        text = text[length..];
        return name;
    }

    private bool Matches(SvgElement? element, ReadOnlySpan<Step> steps)
    {
        if (steps.IsEmpty)
        {
            return true;
        }
        if (element is null)
        {
            return false;
        }
        foreach (var condition in steps[^1].Conditions)
        {
            if (!Matches(element, condition))
            {
                return false;
            }
        }
        var parent = element.Parent;
        if (steps[^1].IsChild || steps.Length == 1)
        {
            return Matches(parent, steps[..^1]);
        }
        for (; parent is not null; parent = parent.Parent)
        {
            _context.Spend(2); // A hostile selector tries all ways to go up
            if (Matches(parent, steps[..^1]))
            {
                return true;
            }
        }
        return false;
    }

    private bool Matches(SvgElement element, in Condition condition)
    {
        _context.Spend(1);
        switch (condition.Kind)
        {
            case ConditionKind.Any:
                return true;
            case ConditionKind.Type:
                return element.Name == condition.Name;
            case ConditionKind.Id:
                return IsEqual(element.Find("id"), condition.Name);
            case ConditionKind.Attribute:
                return element.Find(condition.Name) is { } value && (condition.Value is null || IsEqual(value, condition.Value));
            default:
                if (element.Find("class") is not { } names)
                {
                    return false;
                }
                _context.Spend(names.Length / 8);
                foreach (var range in names.AsSpan().SplitAny(SvgText.Spaces))
                {
                    if (names.AsSpan(range).SequenceEqual(condition.Name))
                    {
                        return true;
                    }
                }
                return false;
        }
    }

    // Two long texts of the same length take time
    private bool IsEqual(string? text, string other)
    {
        _context.Spend(other.Length / 16);
        return text == other;
    }

    private enum ConditionKind : byte
    {
        Any,
        Type,
        Id,
        Class,
        Attribute,
    }

    /// <summary>What an element must have.</summary>
    private readonly record struct Condition(ConditionKind Kind, string Name, string? Value);

    /// <summary>A step of a selector.</summary>
    /// <param name="Conditions">What an element must have.</param>
    /// <param name="IsChild">Whether the element is a child of the one of the step before, and not only somewhere in it.</param>
    private sealed record Step(Condition[] Conditions, bool IsChild);

    /// <summary>A property with its value.</summary>
    private readonly record struct Declaration(string Name, string Value, bool IsImportant);

    /// <summary>What counts for the elements of a selector.</summary>
    /// <param name="Steps">The selector.</param>
    /// <param name="Specificity">The numbers of its names, of its classes with its attributes, and of its types. Many of one kind are never as much as one of the kind before.</param>
    /// <param name="Declarations">The properties.</param>
    private sealed record Rule(Step[] Steps, (int Ids, int Classes, int Types) Specificity, List<Declaration> Declarations);
}
