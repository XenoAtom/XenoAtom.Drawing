namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>The files of the repository that a reader sees. All paths are relative to its root, with forward slashes.</summary>
internal static class Repository
{
    public static string Root { get; } = FindRoot();

    /// <summary>Gets the pages: the readme, the docs for who works on the library, the website, the namespaces of its API reference, and the skills.</summary>
    public static IEnumerable<string> GetPages() => ["readme.md", .. GetFiles("doc", "*.md"), .. GetFiles("site", "*.md"), .. GetNamespacePages(), .. GetSkillPages()];

    /// <summary>Gets the files of the skills for agents.</summary>
    public static IEnumerable<string> GetSkillPages() => GetFiles("skills", "*.md");

    /// <summary>Gets the descriptions of the namespaces for the API reference.</summary>
    public static IEnumerable<string> GetNamespacePages() => GetFiles("src", "*.md").Where(static path => path.Contains("/apidocs/", StringComparison.Ordinal));

    /// <summary>Gets the pages of the website that have a place in its menu.</summary>
    public static IEnumerable<string> GetSitePages() => GetFiles("site", "*.md").Where(static path => !path.EndsWith("/AGENTS.md", StringComparison.Ordinal));

    /// <summary>Gets the files of a folder and of the ones in it, without what a build writes.</summary>
    public static IEnumerable<string> GetFiles(string folder, string pattern)
        => Directory.EnumerateFiles(Path.Combine(Root, folder), pattern, SearchOption.AllDirectories)
            .Select(static path => Path.GetRelativePath(Root, path).Replace('\\', '/'))
            .Where(static path => !path.Contains("/obj/", StringComparison.Ordinal) && !path.Contains("/bin/", StringComparison.Ordinal) && !path.Contains("/.lunet/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    public static string Read(string path) => File.ReadAllText(Path.Combine(Root, path)).ReplaceLineEndings("\n");

    /// <summary>Tells whether there is a file or a folder with exactly this name. GitHub makes a difference between a and A, Windows and macOS do not.</summary>
    public static bool Exists(string path)
    {
        var folder = Root;
        foreach (var name in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Directory.Exists(folder) || !Directory.EnumerateFileSystemEntries(folder).Any(entry => Path.GetFileName(entry.AsSpan()).SequenceEqual(name)))
            {
                return false;
            }
            folder = Path.Combine(folder, name);
        }
        return true;
    }

    private static string FindRoot()
    {
        for (var folder = AppContext.BaseDirectory; folder is not null; folder = Path.GetDirectoryName(folder))
        {
            if (File.Exists(Path.Combine(folder, "src", "XenoAtom.Drawing.slnx")))
            {
                return folder;
            }
        }
        throw new InvalidOperationException($"{AppContext.BaseDirectory} is not in the repository.");
    }
}
