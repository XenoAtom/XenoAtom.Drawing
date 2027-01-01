using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>
/// The skills for agents, which the packages bring. <see cref="CodeTests"/> compiles their code and <see cref="LinkTests"/> follows their links. These tests check
/// the rules of https://agentskills.io/specification and of doc/development.md. The target <c>CheckSkills</c> in Library.props looks into the finished package.
/// </summary>
[TestClass]
public partial class SkillTests
{
    private const BindingFlags PublicMembers = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;

    // Names in the text that are none of the API: of other libraries, of formats and of files
    private static readonly HashSet<string> s_otherNames =
    [
        // System.Drawing and Skia
        "DashStyle", "DrawArc", "DrawCircle", "DrawRectangle", "DrawString", "DrawText", "GetPixel", "Modulate", "RotateTransform", "System.Drawing", "TranslateTransform",
        // Other user interfaces, and the formats of their bitmaps
        "Bgra32", "CompositionSurfaceVisual", "Format32bppArgb", "Pbgra32", "RenderScaling", "WindowDisplayChanged", "WriteableBitmap",
        // macOS
        "AutoreleasePool", "CVPixelBuffer", "CVPixelBufferRef", "NSScreen",
        // SVG
        "BackgroundImage", "FillPaint", "SourceGraphic", "StrokePaint",
        // .NET
        "HttpClient", "NaN", "ToUpper", "TryWrite",
        // A package, its setting, and methods of the examples
        "GetCover", "Show", "XenoAtom", "XenoAtomGraphicsMoltenVK",
    ];

    public static IEnumerable<string> Skills => Directory.EnumerateDirectories(Path.Combine(Repository.Root, "skills")).Select(static folder => Path.GetFileName(folder)).Order(StringComparer.Ordinal);

    public static IEnumerable<string> Pages => Repository.GetSkillPages();

    /// <summary>An agent of a user always has the descriptions of all skills in its context, so they are short.</summary>
    [TestMethod]
    [DynamicData(nameof(Skills))]
    public void FrontMatter_FollowsTheSpecification(string skill)
    {
        var header = FrontMatter.Match(Repository.Read($"skills/{skill}/SKILL.md"));
        Assert.IsTrue(header.Success, "The file does not begin with a name and a description, each on one line");
        Assert.AreEqual(skill, header.Groups["name"].Value, "The name is the one of the folder");
        Assert.MatchesRegex(SkillName, skill);
        Assert.IsLessThanOrEqualTo(64, skill.Length);
        var description = header.Groups["description"].Value;
        Assert.IsLessThanOrEqualTo(420, description.Length, "About 100 tokens");
        Assert.DoesNotContain(": ", description, "YAML needs quotes for it");
        Assert.DoesNotContain(" #", description, "YAML needs quotes for it");
        Assert.Contains("Use ", description, "It says when to use the skill");
    }

    /// <summary>A file is read as a whole, so it is small. Code has about 3.5 characters for each token.</summary>
    [TestMethod]
    [DynamicData(nameof(Pages))]
    public void Page_IsSmall(string page)
    {
        var text = Repository.Read(page);
        Assert.IsLessThan(7000, text.Length, "About 2000 tokens");
        Assert.IsLessThan(200, text.Count('\n'));
    }

    [TestMethod]
    [DynamicData(nameof(Skills))]
    public void Skill_LeadsToEachReference(string skill)
    {
        var files = Repository.GetFiles($"skills/{skill}", "*").Select(path => path[$"skills/{skill}/".Length..]).Where(static path => path != "SKILL.md").ToArray();
        Assert.AreEqual("", string.Join('\n', files.Where(static path => !Reference.IsMatch(path))), "Files that are not in references/");
        var links = LinkTests.GetLinks($"skills/{skill}/SKILL.md").Select(static link => link.Target).Distinct().Order(StringComparer.Ordinal);
        Assert.AreEqual(string.Join('\n', files), string.Join('\n', links));
    }

    /// <summary>Each skill is copied for itself, without the repository around it, and a user can leave one out.</summary>
    [TestMethod]
    [DynamicData(nameof(Pages))]
    public void Links_StayInTheSkill(string page)
    {
        var folder = string.Join('/', page.Split('/')[..2]) + "/";
        var wrong = from link in LinkTests.GetLinks(page)
                    where !AbsoluteAddress.IsMatch(link.Target)
                    let path = new Uri(new Uri(new Uri("file:///"), page), link.Target).AbsolutePath.TrimStart('/')
                    where !path.StartsWith(folder, StringComparison.Ordinal)
                    select $"{page}:{link.Line}: {link.Target}";
        Assert.AreEqual("", string.Join('\n', wrong));
        var unknown = SkillReference.Matches(Repository.Read(page)).Select(static match => match.Value.Trim('`')).Where(static name => !Skills.Contains(name));
        Assert.AreEqual("", string.Join('\n', unknown), "Names of skills that do not exist");
    }

    /// <summary>The first skill names all others.</summary>
    [TestMethod]
    public void FirstSkill_NamesTheOthers()
    {
        var text = Repository.Read("skills/xenoatom-drawing/SKILL.md");
        Assert.AreEqual("", string.Join('\n', Skills.Where(skill => skill != "xenoatom-drawing" && !text.Contains($"`{skill}`", StringComparison.Ordinal))));
    }

    /// <summary>When two packages bring a skill of the same name, the installer takes none of them.</summary>
    [TestMethod]
    public void Skills_AreInOnePackage()
    {
        var packed = from library in CodeTests.Libraries
                     from property in XDocument.Load(Path.Combine(Repository.Root, "src", library, $"{library}.csproj")).Descendants("PackageSkills")
                     from skill in property.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                     orderby skill
                     select skill;
        Assert.AreEqual(string.Join('\n', Skills), string.Join('\n', packed));
    }

    /// <summary>Tables and sentences are not compiled, so this looks for the names of the API in them.</summary>
    [TestMethod]
    [DynamicData(nameof(Pages))]
    public void Names_Exist(string page)
    {
        var wrong = new List<string>();
        var isMapping = Path.GetFileName(page).StartsWith("from-", StringComparison.Ordinal);
        foreach (var (line, text) in LinkTests.GetTextLines(page))
        {
            // The first column of a mapping has the names of another library
            var own = isMapping && text.StartsWith('|') && text.IndexOf(" | ", StringComparison.Ordinal) is > 0 and var end ? text[end..] : text;
            foreach (var code in InlineCode.Matches(own).Select(static match => Quoted.Replace(match.Groups["code"].Value, "")))
            {
                foreach (Match match in ApiName.Matches(code))
                {
                    var parts = match.Value.Split('.');
                    if (!Exists(parts))
                    {
                        wrong.Add($"{page}:{line}: {match.Value}");
                    }
                }
            }
        }
        Assert.AreEqual("", string.Join('\n', wrong.Distinct()));
    }

    [TestMethod]
    public void Names_AreFound()
    {
        // Without this, a change of the search could leave the other test without anything to do
        Assert.IsTrue(Exists(["PictureRecorder", "FillRect"]));
        Assert.IsTrue(Exists(["FillRect"]));
        Assert.IsTrue(Exists(["Math", "Round"]));
        Assert.IsFalse(Exists(["PictureRecorder", "FillCircle"]));
        Assert.IsFalse(Exists(["FillCircle"]));
        Assert.IsFalse(Exists(["Recorder"]));
        Assert.IsFalse(Exists(["TextureImage", "DeviceTexture"]), "It is internal");
        Assert.AreEqual("PictureRecorder.Clear", ApiName.Match("PictureRecorder.Clear()").Value);
    }

    private static bool Exists(string[] parts)
    {
        if (s_otherNames.Contains(string.Join('.', parts)) || s_otherNames.Contains(parts[0]))
        {
            return true;
        }
        if (ApiNames.Namespaces.Contains(string.Join('.', parts)))
        {
            return true;
        }
        return parts.Length > 1 && ApiNames.Types.TryGetValue(parts[^2], out var types)
            ? types.Any(type => ApiNames.HasMember(type, parts[^1]))
            : ApiNames.Types.ContainsKey(parts[^1]) || ApiNames.Members.Contains(parts[^1]);
    }

    /// <summary>The names of the packages and of what they are built on, and of .NET.</summary>
    private static class ApiNames
    {
        static ApiNames()
        {
            Assembly[] others = [typeof(XenoAtom.Graphics.GraphicsDevice).Assembly, typeof(Pomme.Metal).Assembly, typeof(Pomme.QuartzCore).Assembly, typeof(Pomme.CoreVideo).Assembly, typeof(SDL3.SDL).Assembly,
                typeof(object).Assembly, typeof(Console).Assembly, typeof(Enumerable).Assembly, typeof(System.IO.Compression.GZipStream).Assembly, typeof(System.Collections.Concurrent.ConcurrentBag<>).Assembly, typeof(Parallel).Assembly];
            var own = SiteTests.PublicTypes.ToArray();
            var all = own.Concat(others.Distinct().SelectMany(static assembly => assembly.GetExportedTypes())).ToArray();
            Types = all.ToLookup(static type => type.Name.Split('`')[0]).ToDictionary(static group => group.Key, static group => group.ToArray());
            // Only the own members, and the ones of the graphics library: with all of .NET, nearly each word would be one
            Members = [.. own.Concat(typeof(XenoAtom.Graphics.GraphicsDevice).Assembly.GetExportedTypes()).Concat(typeof(Pomme.QuartzCore).Assembly.GetExportedTypes())
                .SelectMany(static type => type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)).Select(static member => member.Name),
                .. typeof(Pomme.Metal).GetNestedTypes().Where(static type => type.Name.StartsWith("MTL", StringComparison.Ordinal)).SelectMany(GetMetalNames)];
            Namespaces = [.. all.Select(static type => type.Namespace).OfType<string>(), .. CodeTests.Libraries];
        }

        // The values of an enum begin with its name, which a table can leave out
        private static IEnumerable<string> GetMetalNames(Type type)
            => type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .SelectMany(member => member.Name.StartsWith(type.Name, StringComparison.Ordinal) ? [member.Name, member.Name[type.Name.Length..]] : new[] { member.Name });

        public static Dictionary<string, Type[]> Types { get; }

        public static HashSet<string> Members { get; }

        public static HashSet<string> Namespaces { get; }

        public static bool HasMember(Type type, string name)
            => type.GetMembers(PublicMembers).Any(member => member.Name == name)
                || type.GetInterfaces().Any(parent => parent.GetMember(name).Length > 0);
    }

    [GeneratedRegex(@"\A---\nname: (?<name>\S+)\ndescription: (?<description>\S[^\n]*)\n---\n# ")]
    private static partial Regex FrontMatter { get; }

    [GeneratedRegex(@"^xenoatom-drawing(?:-[a-z0-9]+)*$")]
    private static partial Regex SkillName { get; }

    [GeneratedRegex(@"^references/[a-z0-9-]+\.md$")]
    private static partial Regex Reference { get; }

    [GeneratedRegex("^https://")]
    private static partial Regex AbsoluteAddress { get; }

    [GeneratedRegex("`xenoatom-drawing[a-z0-9-]*`")]
    private static partial Regex SkillReference { get; }

    [GeneratedRegex("`(?<code>[^`]+)`")]
    private static partial Regex InlineCode { get; }

    [GeneratedRegex("""
        "[^"]*"|'[^']*'
        """)]
    private static partial Regex Quoted { get; }

    [GeneratedRegex(@"(?<![\w.#/-])[A-Z]\w*[a-z]\w*(?:\.[A-Z]\w*)*(?![\w/-]|\.[a-z])")]
    private static partial Regex ApiName { get; }
}
