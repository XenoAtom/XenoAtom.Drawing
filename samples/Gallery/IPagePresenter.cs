namespace Gallery;

/// <summary>The color mode requested for a window.</summary>
internal enum WindowColorMode
{
    /// <summary>Standard sRGB window (default).</summary>
    Srgb,

    /// <summary>Display P3 wide gamut with the sRGB curve.</summary>
    DisplayP3,

    /// <summary>Extended linear 16-bit float HDR (scRGB on Windows, linear EDR on macOS).</summary>
    Hdr,

    /// <summary>Rec. 2020 with the PQ (ST 2084) curve.</summary>
    Pq,
}

/// <summary>What became of a frame.</summary>
internal enum PageStatus
{
    /// <summary>The window shows it, maybe since an earlier frame.</summary>
    Shown,

    /// <summary>The window has just changed: draw the page again.</summary>
    Changed,

    /// <summary>The window has no pixels, because it is minimized, for example. There is nothing to draw until it changes.</summary>
    Hidden,
}

/// <summary>Shows pages in a window, with one of the interfaces of the GPU.</summary>
internal interface IPagePresenter : IDisposable
{
    /// <summary>Gets the colors and the format in use for the title, or null before the first frame.</summary>
    string? ActiveFormat { get; }

    /// <summary>Changes the colors of the window. If it cannot have them, they are those of sRGB.</summary>
    void SetColorMode(WindowColorMode mode);

    /// <summary>Draws a page as large as it fits into the window, and shows it.</summary>
    /// <param name="page">The page.</param>
    /// <param name="seconds">The time of an animation.</param>
    /// <param name="width">The width of the window in pixels of the screen, now.</param>
    /// <param name="height">The height of the window.</param>
    PageStatus Show(Page page, double seconds, uint width, uint height);

    /// <summary>Makes the next frame a complete one, because the window has lost its pixels.</summary>
    void Invalidate();
}
