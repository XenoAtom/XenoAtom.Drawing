using System.Globalization;
using Gallery;
using Gallery.Pages;
using XenoAtom.Graphics;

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
        return DrawFrames();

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
            Gallery frames                                                      Checks that no frame of a window allocates memory. It needs
                                                                                VK_EXT_headless_surface, which Lavapipe has

            --check  Fails if the validation layer of Vulkan has a message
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
            case "--scale" when i + 1 < options.Length && double.TryParse(options[i + 1], CultureInfo.InvariantCulture, out scale) && scale is > 0 and <= 16:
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
    return writer.HasMessages ? 1 : 0; // After Dispose, which finds what is still alive
}

int DrawFrames()
{
    // The same as the window, with a surface that nothing shows
    using var manager = GraphicsManager.Create();
    using var device = manager.GetBestAdapter().CreateDevice();
    using var presenter = new PagePresenter(device, SwapchainSource.CreateHeadless());
    var result = 0;
    foreach (var (name, create) in pages)
    {
        var page = create();
        Show(page, 0, 40, 640, 400); // Another size than before, and what is only made once
        Show(page, 0, 40, 800, 500);
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        Show(page, 40, 80, 800, 500);
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Console.WriteLine($"{name}: {bytes} bytes in 40 frames");
        result |= bytes == 0 ? 0 : 1;
    }
    return result;

    void Show(Page page, int from, int to, uint width, uint height)
    {
        for (var i = from; i < to; i++)
        {
            presenter.Show(page, i / 60.0, width, height);
        }
    }
}
