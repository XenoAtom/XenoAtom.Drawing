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

    /// <summary>The same picture with another scale. The shapes that move by themselves do that instead.</summary>
    Changed,
}
