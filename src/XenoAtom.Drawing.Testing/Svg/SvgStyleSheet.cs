using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace XenoAtom.Drawing.Testing.Svg;

/// <summary>The rules of all <c>style</c> elements, with simple selectors.</summary>
internal sealed partial class SvgStyleSheet
{
    private readonly List<(Selector[] Steps, int Specificity, List<(string Name, string Value, bool IsImportant)> Values)> _rules = [];

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comment { get; }

    [GeneratedRegex(@"([^{}]+)\{([^{}]*)\}")]
    private static partial Regex Rule { get; }

    [GeneratedRegex(@"\G\s*(>?)\s*((?:[^\s>\[]|\[[^\]]*\])+)")]
    private static partial Regex Step { get; }

    [GeneratedRegex(@"\G(?:(?<name>\*|[\w-]+)|\#(?<id>[\w-]+)|\.(?<class>[\w-]+)|\[(?<attribute>[\w-]+)(?:=[""']?(?<value>[^\]""']*)[""']?)?\])")]
    private static partial Regex Condition { get; }

    public SvgStyleSheet(XElement root)
    {
        foreach (var element in root.DescendantsAndSelf().Where(element => element.Name == SvgReader.Namespace + "style"))
        {
            var type = (string?)element.Attribute("type");
            if (string.IsNullOrEmpty(type) || type.Equals("text/css", StringComparison.OrdinalIgnoreCase))
            {
                Add(Comment.Replace(element.Value, ""));
            }
        }
        _rules = [.. _rules.OrderBy(rule => rule.Specificity)]; // Rules with the same one keep their order
    }

    /// <summary>Gets what an element says itself about its properties: its attributes, the rules, and its attribute <c>style</c>.</summary>
    public IReadOnlyDictionary<string, string> GetValues(XElement element)
    {
        var values = new Dictionary<string, string>();
        foreach (var attribute in element.Attributes())
        {
            if (attribute.Name.ToString().StartsWith("marker-"))
            {
                throw new SvgNotSupportedException("markers");
            }
            if (SvgStyle.IsAttribute(attribute.Name.ToString()))
            {
                values[attribute.Name.LocalName] = attribute.Value;
            }
        }

        var rules = _rules.Where(rule => Matches(element, rule.Steps)).SelectMany(rule => rule.Values)
            .Concat(ParseValues(Comment.Replace((string?)element.Attribute("style") ?? "", ""))).ToArray();
        foreach (var (name, value, _) in rules.Where(rule => !rule.IsImportant).Concat(rules.Where(rule => rule.IsImportant)))
        {
            values[name] = SvgStyle.IsKnown(name) ? value : throw new SvgNotSupportedException($"the property '{name}' in a style");
        }
        if (element.Name.LocalName == "tspan")
        {
            values.Remove("text-rendering"); // It is only for a whole text
        }
        return values;
    }

    private void Add(string text)
    {
        if (text.Contains('@'))
        {
            throw new SvgNotSupportedException("rules with '@' in a style");
        }
        foreach (Match rule in Rule.Matches(text))
        {
            var values = ParseValues(rule.Groups[2].Value).ToList();
            foreach (var selector in rule.Groups[1].Value.Split(','))
            {
                var steps = ParseSelector(selector.Trim());
                _rules.Add((steps, steps.Sum(step => step.Specificity), values));
            }
        }
    }

    private static IEnumerable<(string Name, string Value, bool IsImportant)> ParseValues(string text)
    {
        foreach (var part in text.Split(';'))
        {
            var colon = part.IndexOf(':');
            if (colon > 0)
            {
                var value = part[(colon + 1)..].Trim();
                var isImportant = value.EndsWith("!important", StringComparison.OrdinalIgnoreCase);
                yield return (part[..colon].Trim(), isImportant ? value[..^10].Trim() : value, isImportant);
            }
        }
    }

    private static Selector[] ParseSelector(string text)
    {
        var steps = new List<Selector>();
        var end = 0;
        for (var step = Step.Match(text); step.Success; step = step.NextMatch())
        {
            var (conditions, length, specificity) = (new List<Func<XElement, bool>>(), 0, 0);
            var part = step.Groups[2].Value;
            for (var match = Condition.Match(part); match.Success; match = match.NextMatch())
            {
                var (name, id, type, attribute, value) = (match.Groups["name"], match.Groups["id"].Value, match.Groups["class"].Value, match.Groups["attribute"], match.Groups["value"]);
                conditions.Add(name.Success ? element => name.Value == "*" || element.Name.LocalName == name.Value
                    : attribute.Success ? element => element.Attribute(attribute.Value) is { } found && (!value.Success || found.Value == value.Value)
                    : id != "" ? element => (string?)element.Attribute("id") == id
                    : element => ((string?)element.Attribute("class") ?? "").Split().Contains(type));
                specificity += name.Success ? name.Value == "*" ? 0 : 1 : id != "" ? 10000 : 100;
                length += match.Length;
            }
            if (length != part.Length)
            {
                break;
            }
            steps.Add(new([.. conditions], specificity, step.Groups[1].Length > 0));
            end = step.Index + step.Length;
        }
        return end == text.Length ? [.. steps] : throw new SvgNotSupportedException($"the selector '{text}'");
    }

    private static bool Matches(XElement? element, ReadOnlySpan<Selector> steps)
    {
        if (steps.IsEmpty)
        {
            return true;
        }
        if (element is null || !Array.TrueForAll(steps[^1].Conditions, condition => condition(element)))
        {
            return false;
        }
        var parent = element.Parent;
        if (steps[^1].IsChild || steps.Length == 1)
        {
            return Matches(parent, steps[..^1]);
        }
        for (; parent is not null; parent = parent.Parent)
        {
            if (Matches(parent, steps[..^1]))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A step of a selector.</summary>
    /// <param name="Conditions">What an element must have.</param>
    /// <param name="Specificity">How much it counts.</param>
    /// <param name="IsChild">Whether the element is a child of the one of the step before, and not only somewhere in it.</param>
    private sealed record Selector(Func<XElement, bool>[] Conditions, int Specificity, bool IsChild);
}
