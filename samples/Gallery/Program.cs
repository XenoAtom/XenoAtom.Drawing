using System.Globalization;
using Gallery;
using Gallery.Pages;

// The pages. Each one is a file in the folder Pages
(string Name, Func<Page> Create)[] pages =
[
    ("shapes", static () => new ShapesPage()),
    ("strokes", static () => new StrokesPage()),
    ("paths", static () => new PathsPage()),
    ("gradients", static () => new GradientsPage()),
    ("images", static () => new ImagesPage()),
    ("text", static () => new TextPage()),
    ("lcd-text", static () => new LcdTextPage()),
    ("color-fonts", static () => new ColorFontsPage()),
    ("clips", static () => new ClipsPage()),
    ("layers", static () => new LayersPage()),
    ("masks", static () => new MasksPage()),
    ("shadows", static () => new ShadowsPage()),
    ("effects", static () => new EffectsPage()),
    ("backdrops", static () => new BackdropsPage()),
    ("transforms", static () => new TransformsPage()),
    ("interface", static () => new InterfacePage()),
    ("animation", static () => new AnimationPage()),
];

switch (args)
{
    case ["list"]:
        foreach (var (name, _) in pages)
        {
            Console.WriteLine(name);
        }
        return 0;

    case ["png", .. var options]:
        return DrawFiles(options);

    case ["frames"]:
        return FrameCheck.RunWithSurface(pages) ? 0 : 1;

    case ["frames", "--texture"]:
        return FrameCheck.RunWithTexture(pages) ? 0 : 1;

    case ["window"] when OperatingSystem.IsWindows():
        GalleryWindow.Run(pages);
        return 0;

    case ["window"]:
        Console.Error.WriteLine("There is no window on this system yet: `Gallery png --output pages` writes the pages to files.");
        return 1;

    default:
        Console.WriteLine("""
            Gallery list                                                        The names of the pages
            Gallery png [page ...] [--output <folder>] [--scale <n>] [--check]  Draws pages into PNG files, by default all with a scale of 2
            Gallery window                                                      Shows them in a window, on Windows. The arrow keys change the page
            Gallery frames [--texture]                                          Checks that the frames of a window allocate no memory. It needs
                                                                                VK_EXT_headless_surface, which Lavapipe has

            --check    Fails if the validation layer of Vulkan has a message, or is not there
            --texture  Draws the frames into a texture, which works on each system
            """);
        return args is [] or ["--help"] ? 0 : 1;
}

int DrawFiles(ReadOnlySpan<string> options)
{
    var folder = ".";
    var scale = 2.0;
    var isChecked = false;
    var chosen = new List<(string Name, Func<Page> Create)>();
    for (var i = 0; i < options.Length; i++)
    {
        switch (options[i])
        {
            case "--output" when i + 1 < options.Length:
                folder = options[++i];
                break;
            case "--scale" when i + 1 < options.Length && double.TryParse(options[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out scale) && scale is > 0 and <= 16:
                i++;
                break;
            case "--check":
                isChecked = true;
                break;
            case var name when Array.Find(pages, item => item.Name == name) is { Create: not null } page:
                chosen.Add(page);
                break;
            default:
                Console.Error.WriteLine($"There is no page and no option '{options[i]}', or its value is missing or wrong.");
                return 1;
        }
    }

    Directory.CreateDirectory(folder);
    var writer = new PngWriter(scale, isChecked);
    using (writer)
    {
        foreach (var (name, create) in chosen.Count == 0 ? pages : [.. chosen])
        {
            var path = Path.Combine(folder, $"{name}.png");
            writer.Save(create(), path);
            Console.WriteLine(path);
        }
    }
    return writer.HasFailed ? 1 : 0; // After Dispose, which finds what is still alive
}
