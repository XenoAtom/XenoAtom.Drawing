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
        "animation", "animation-name", "background", "background-image", "clip", "cx", "cy", "d", "font-size-adjust", "font-variation-settings", "height", "mask-border", "mask-image", "offset-path",
        "perspective", "r", "rotate", "rx", "ry", "scale", "text-decoration-line", "text-overflow", "text-shadow", "text-transform", "translate", "white-space", "width", "x", "y",
    ];

    // Classes that an element only has while somebody uses it. Without a mouse, it never has them.
    private static readonly HashSet<string> s_states = ["active", "focus", "focus-visible", "focus-within", "hover", "target", "visited"];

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
                (values ??= [])[name] = new(value.Trim(), null);
            }
        }

        List<Declaration>? important = null;
        _context.Spend(_rules.Count);
        foreach (var rule in _rules)
        {
            if (Matches(element, rule.Steps))
            {
                _context.Spend(rule.Declarations.Count);
                foreach (var declaration in rule.Declarations)
                {
                    Set(declaration);
                }
            }
        }
        if (element["style"] is { } style)
        {
            foreach (var declaration in ParseDeclarations(RemoveComments(style), element.Line))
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
            values ??= [];
            values[name] = new(value, values.GetValueOrDefault(name));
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
            var end = rest.IndexOfAny('{', ';');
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

            end = rest.IndexOf('}');
            var block = end < 0 ? rest : rest[..end];
            rest = end < 0 ? default : rest[(end + 1)..];
            var declarations = ParseDeclarations(block, line);
            foreach (var range in selectors.Split(','))
            {
                var selector = selectors[range].Trim(SvgText.Spaces);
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
            var next = text.IndexOfAny('{', '}');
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
        var start = text.IndexOf("/*", StringComparison.Ordinal);
        if (start < 0)
        {
            return text;
        }
        var builder = new StringBuilder();
        var end = 0;
        while (start >= 0)
        {
            builder.Append(text, end, start - end);
            end = text.IndexOf("*/", start + 2, StringComparison.Ordinal);
            if (end < 0)
            {
                return builder.ToString();
            }
            end += 2;
            start = text.IndexOf("/*", end, StringComparison.Ordinal);
        }
        return builder.Append(text, end, text.Length - end).ToString();
    }

    private List<Declaration> ParseDeclarations(ReadOnlySpan<char> text, int line)
    {
        const string importantWord = "important";
        var declarations = new List<Declaration>();
        foreach (var range in text.Split(';'))
        {
            var part = text[range];
            var colon = part.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }
            var name = part[..colon].Trim(SvgText.Spaces).ToString().ToLowerInvariant();
            var value = part[(colon + 1)..].Trim(SvgText.Spaces);
            var isImportant = value.EndsWith(importantWord, StringComparison.OrdinalIgnoreCase) && value[..^importantWord.Length].TrimEnd(SvgText.Spaces) is [.., '!'];
            value = isImportant ? value[..value.LastIndexOf('!')].TrimEnd(SvgText.Spaces) : value;
            if (name == "marker")
            {
                var marker = value.ToString();
                declarations.AddRange([new("marker-start", marker, isImportant), new("marker-mid", marker, isImportant), new("marker-end", marker, isImportant)]);
            }
            else if (name == "font")
            {
                AddFont(value, isImportant, declarations);
            }
            else if (SvgStyle.IsKnown(name))
            {
                declarations.Add(new(name, value.ToString(), isImportant));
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
        if (value is "initial" or "inherit" or "unset" or "revert" or "revert-layer")
        {
            var word = value.ToString();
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
            var word = value[..end].ToString();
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
                value = value[Math.Max(0, value.IndexOfAny(SvgText.Spaces))..].TrimStart(SvgText.Spaces);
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
                text = text[1..];
                var name = ReadName(ref text);
                if (name == "")
                {
                    return false;
                }
                string? value = null;
                if (start == '[')
                {
                    var end = text.IndexOf(']');
                    if (end < 0 || (end > 0 && text[0] != '='))
                    {
                        return false;
                    }
                    value = end > 0 ? text[1..end].Trim("\"'").ToString() : null;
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

    private static string ReadName(ref ReadOnlySpan<char> text)
    {
        var length = 0;
        while (length < text.Length && (char.IsLetterOrDigit(text[length]) || text[length] is '-' or '_'))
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
        switch (condition.Kind)
        {
            case ConditionKind.Any:
                return true;
            case ConditionKind.Type:
                return element.Name == condition.Name;
            case ConditionKind.Id:
                return element["id"] == condition.Name;
            case ConditionKind.Attribute:
                return element[condition.Name] is { } value && (condition.Value is null || value == condition.Value);
            default:
                if (element["class"] is not { } names)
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
