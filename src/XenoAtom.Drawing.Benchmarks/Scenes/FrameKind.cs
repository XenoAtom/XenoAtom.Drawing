namespace XenoAtom.Drawing.Benchmarks.Scenes;

/// <summary>What changed since the frame before.</summary>
internal enum FrameKind
{
    /// <summary>All paths and pictures are new.</summary>
    First,

    /// <summary>The picture of the last frame again.</summary>
    Same,

    /// <summary>The same content at another place, some pixels away, recorded again.</summary>
    Scroll,

    /// <summary>
    /// The same content at another place, but not some whole pixels away, recorded again. Every edge and every glyph has another place in its pixels, as in a page while a finger
    /// moves it.
    /// </summary>
    ScrollByParts,

    /// <summary>The same picture with another scale. A scene that moves by itself does that instead.</summary>
    Changed,
}
