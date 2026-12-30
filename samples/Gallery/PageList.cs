using Gallery.Pages;

namespace Gallery;

/// <summary>
/// The pages, each one a file in the folder Pages. A new one gets a line here and a place in site/gallery.md, and <c>Gallery docs</c> draws its picture.
/// </summary>
internal static class PageList
{
    public static (string Name, Func<Page> Create)[] All { get; } =
    [
        // Whole designs
        ("poster", static () => new PosterPage()),
        ("city-map", static () => new CityMapPage()),
        ("dashboard", static () => new DashboardPage()),
        ("typography", static () => new TypographyPage()),
        ("web-page", static () => new WebsitePage()),
        ("music-player", static () => new MusicPlayerPage()),
        ("code-editor", static () => new CodeEditorPage()),
        ("fine-lines", static () => new FineLinesPage()),
        ("interface", static () => new InterfacePage()),
        ("animation", static () => new AnimationPage()),

        // One feature each, in the order of the docs
        ("shapes", static () => new ShapesPage()),
        ("clips", static () => new ClipsPage()),
        ("pictures", static () => new PicturesPage()),
        ("transforms", static () => new TransformsPage()),
        ("paths", static () => new PathsPage()),
        ("path-tools", static () => new PathToolsPage()),
        ("strokes", static () => new StrokesPage()),
        ("svg", static () => new SvgPage()),
        ("known-svg", static () => new KnownSvgPage()),
        ("gradients", static () => new GradientsPage()),
        ("color-mixing", static () => new ColorMixingPage()),
        ("color-spaces", static () => new ColorSpacesPage()),
        ("wide-gamut", static () => new WideGamutPage()),
        ("images", static () => new ImagesPage()),
        ("live-images", static () => new LiveImagesPage()),
        ("surfaces", static () => new SurfacesPage()),
        ("patterns", static () => new PatternsPage()),
        ("web-shapes", static () => new WebShapesPage()),
        ("layers", static () => new LayersPage()),
        ("blend-modes", static () => new BlendModesPage()),
        ("masks", static () => new MasksPage()),
        ("shadows", static () => new ShadowsPage()),
        ("effects", static () => new EffectsPage()),
        ("filters", static () => new FiltersPage()),
        ("backdrops", static () => new BackdropsPage()),
        ("planes", static () => new PlanesPage()),
        ("text", static () => new TextPage()),
        ("text-layout", static () => new TextLayoutPage()),
        ("text-editing", static () => new TextEditingPage()),
        ("text-lines", static () => new TextLinesPage()),
        ("fonts", static () => new FontsPage()),
        ("color-fonts", static () => new ColorFontsPage()),
        ("glyphs", static () => new GlyphsPage()),
        ("small-text", static () => new SmallTextPage()),
    ];
}
