using System.Globalization;
using Gallery;

var pages = PageList.All;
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

    case ["docs", .. var names]:
        return UpdateDocs(names);

    case ["check"]:
        return Check(PageDrawer.CreateWithoutGpu());

    case ["check", "--gpu"]:
        return Check(PageDrawer.CreateWithGpu(isChecked: true));

    case ["frames"]:
        return FrameCheck.RunWithSurface(pages) ? 0 : 1;

    case ["frames", "--texture"]:
        return FrameCheck.RunWithTexture(pages) ? 0 : 1;

    case ["window", .. var windowOptions] when OperatingSystem.IsWindows():
        if (!TryParseWindowMode(windowOptions, out var windowMode))
        {
            return 1;
        }
        GalleryWindow.Run(pages, windowMode);
        return 0;

    case ["window", ..]:
        Console.Error.WriteLine("There is no window on this system yet: `Gallery png --output pages` writes the pages to files.");
        return 1;

    default:
        Console.WriteLine("""
            Gallery list                                                      The names of the pages
            Gallery png [page ...] [--output <folder>] [--scale <n>] [--cpu]  Draws pages into PNG files, by default all with a scale of 2
            Gallery window [--p3|--hdr|--pq]                                  Shows them in a window, on Windows. Arrow keys change page, C cycles color mode
            Gallery docs [page ...]                                           Draws the pictures of doc/gallery.md again: the ones that have changed,
                                                                              or the ones that you name
            Gallery check [--gpu]                                             Fails if a page has no picture in the docs, or looks different there
            Gallery frames [--texture]                                        Checks that the frames of a window allocate no memory. It needs
                                                                              VK_EXT_headless_surface, which Lavapipe has

            --cpu      Draws without a GPU
            --gpu      Draws with the GPU, and also fails if the validation layer of Vulkan has a message, or is not there
            --texture  Draws the frames into a texture, which works on each system
            --p3       Requests a Display P3 swapchain for the window
            --hdr      Requests a 16-bit float scRGB HDR swapchain for the window
            --pq       Requests a Rec. 2020 PQ HDR swapchain for the window
            """);
        return args is [] or ["--help"] ? 0 : 1;
}

int DrawFiles(ReadOnlySpan<string> options)
{
    var folder = ".";
    var scale = 2.0;
    var isWithoutGpu = false;
    var chosen = new List<string>();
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
            case "--cpu":
                isWithoutGpu = true;
                break;
            default:
                chosen.Add(options[i]);
                break;
        }
    }
    if (!TryChoosePages(chosen, out var chosenPages))
    {
        return 1;
    }

    Directory.CreateDirectory(folder);
    using var drawer = isWithoutGpu ? PageDrawer.CreateWithoutGpu() : PageDrawer.CreateWithGpu(isChecked: false);
    foreach (var (name, create) in chosenPages)
    {
        var path = Path.Combine(folder, $"{name}.png");
        drawer.Draw(create(), scale).Save(path);
        Console.WriteLine(path);
    }
    return 0;
}

int UpdateDocs(string[] names)
{
    if (!TryChoosePages(names, out var chosenPages))
    {
        return 1;
    }
    var docs = DocPictures.Find(Environment.CurrentDirectory);
    using var drawer = PageDrawer.CreateWithoutGpu();
    foreach (var (name, create) in chosenPages)
    {
        var picture = drawer.Draw(create(), DocPictures.Scale);
        if (names.Length > 0 || !docs.IsCurrent(name, picture))
        {
            docs.Save(name, picture);
            Console.WriteLine(docs.GetPath(name));
        }
    }
    return 0;
}

int Check(PageDrawer drawer)
{
    var (problems, differences) = DocPictures.Find(Environment.CurrentDirectory).Check(drawer);
    drawer.Dispose();
    foreach (var (name, difference) in differences)
    {
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{name}: {difference:0.00}"));
    }
    foreach (var problem in problems)
    {
        Console.Error.WriteLine(problem);
    }
    Console.WriteLine($"{pages.Length} pages, {problems.Count} problems");
    return problems.Count > 0 || drawer.HasFailed ? 1 : 0; // After Dispose, which finds what is still alive
}

bool TryParseWindowMode(ReadOnlySpan<string> options, out WindowColorMode mode)
{
    mode = WindowColorMode.Srgb;
    if (options.IsEmpty)
    {
        return true;
    }
    if (options.Length == 1)
    {
        switch (options[0])
        {
            case "--p3":
                mode = WindowColorMode.DisplayP3;
                return true;
            case "--hdr":
                mode = WindowColorMode.Hdr;
                return true;
            case "--pq":
                mode = WindowColorMode.Pq;
                return true;
        }
    }
    Console.Error.WriteLine($"Unknown window option '{options[0]}'. Use --p3, --hdr, or --pq.");
    return false;
}

bool TryChoosePages(IReadOnlyList<string> names, out (string Name, Func<Page> Create)[] chosen)
{
    var unknown = names.FirstOrDefault(name => !pages.Any(page => page.Name == name));
    chosen = names.Count == 0 ? pages : [.. pages.Where(page => names.Contains(page.Name))];
    if (unknown is not null)
    {
        Console.Error.WriteLine($"There is no page and no option '{unknown}', or its value is missing or wrong.");
    }
    return unknown is null;
}
