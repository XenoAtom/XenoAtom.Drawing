using System.Globalization;
using Gallery;
using XenoAtom.Drawing;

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

    case ["check", "--metal"]:
        return Check(PageDrawer.CreateWithMetal());

    case ["frames"]:
        return FrameCheck.RunWithSurface(pages) ? 0 : 1;

    case ["frames", "--texture"]:
        return FrameCheck.RunWithTexture(pages) ? 0 : 1;

    case ["frames", "--metal"]:
        if (!MetalPresenter.IsSupported)
        {
            Console.Error.WriteLine("Metal needs a Mac with Apple silicon and macOS 26.");
            return 1;
        }
        return FrameCheck.RunWithMetal(pages) ? 0 : 1;

    case ["window", .. var windowOptions]:
        if (!TryParseWindowMode(windowOptions, out var windowMode, out var usesVulkan))
        {
            return 1;
        }
        try
        {
            GalleryWindow.Run(pages, windowMode, usesVulkan);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Gallery window: {error}");
            return 1;
        }

    default:
        Console.WriteLine("""
            Gallery list                                                      The names of the pages
            Gallery png [page ...] [--output <folder>] [--scale <n>] [--cpu]  Draws pages into PNG files, by default all with a scale of 2
                    [--area <left,top,width,height>]                          Only this part, in units: a page has 800 x 500
            Gallery window [--p3|--hdr|--pq] [--vulkan]                       Arrow keys or Page Up/Down change page, C cycles color mode, Escape closes
            Gallery docs [page ...]                                           Draws the pictures of site/gallery.md and the banner again: the ones that
                                                                              have changed, or the pages that you name
            Gallery check [--gpu|--metal]                                     Fails if a page has no picture in the docs, or if it or the banner looks
                                                                              different there
            Gallery frames [--texture|--metal]                                Checks that the frames of a window allocate no memory. It needs
                                                                              VK_EXT_headless_surface, which Lavapipe has

            --cpu      Draws without a GPU
            --metal    Draws with Metal, on a Mac
            --gpu      Draws with Vulkan, and also fails if the validation layer of Vulkan has a message, or is not there
            --texture  Draws the frames into a texture, which works on each system
            --vulkan   Uses Vulkan for the window, also on a Mac where Metal is the default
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
    var area = new RectF64(0, 0, Page.Width, Page.Height);
    var isWithoutGpu = false;
    var chosen = new List<string>();
    for (var i = 0; i < options.Length; i++)
    {
        switch (options[i])
        {
            case "--output" when i + 1 < options.Length:
                folder = options[++i];
                break;
            case "--scale" when i + 1 < options.Length && double.TryParse(options[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out scale) && scale > 0:
                i++;
                break;
            case "--area" when i + 1 < options.Length && TryParseArea(options[i + 1], out area):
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
    if (Math.Max(area.Width, area.Height) * scale > 16384)
    {
        Console.Error.WriteLine("A picture can have up to 16384 pixels in each direction.");
        return 1;
    }

    Directory.CreateDirectory(folder);
    using var drawer = isWithoutGpu ? PageDrawer.CreateWithoutGpu() : PageDrawer.CreateWithGpu(isChecked: false);
    foreach (var (name, create) in chosenPages)
    {
        var path = Path.Combine(folder, $"{name}.png");
        drawer.Draw(create, scale, area).Save(path);
        Console.WriteLine(path);
    }
    return 0;
}

static bool TryParseArea(string text, out RectF64 area)
{
    Span<double> numbers = stackalloc double[4];
    var count = 0;
    foreach (var part in text.AsSpan().Split(','))
    {
        if (count == numbers.Length || !double.TryParse(text.AsSpan(part), NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[count++]))
        {
            area = default;
            return false;
        }
    }
    area = RectF64.FromSize(numbers[0], numbers[1], numbers[2], numbers[3]);
    return count == numbers.Length && area is { Width: > 0, Height: > 0 };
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
        Update(docs.GetPath(name), drawer.Draw(create, DocPictures.Scale));
    }
    if (names.Length == 0)
    {
        Update(docs.BannerPath, Banner.Draw(drawer));
    }
    return 0;

    void Update(string path, Bitmap picture)
    {
        if (names.Length > 0 || !DocPictures.IsCurrent(path, picture))
        {
            DocPictures.Save(path, picture);
            Console.WriteLine(path);
        }
    }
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

bool TryParseWindowMode(ReadOnlySpan<string> options, out WindowColorMode mode, out bool usesVulkan)
{
    (mode, usesVulkan) = (WindowColorMode.Srgb, false);
    foreach (var option in options)
    {
        switch (option)
        {
            case "--p3":
                mode = WindowColorMode.DisplayP3;
                break;
            case "--hdr":
                mode = WindowColorMode.Hdr;
                break;
            case "--pq":
                mode = WindowColorMode.Pq;
                break;
            case "--vulkan":
                usesVulkan = true;
                break;
            default:
                Console.Error.WriteLine($"Unknown window option '{option}'. Use --p3, --hdr, --pq or --vulkan.");
                return false;
        }
    }
    return true;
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
