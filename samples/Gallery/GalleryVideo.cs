using XenoAtom.Drawing;

namespace Gallery;

/// <summary>A video for the renderers of Vulkan and Metal, each of which has its own <c>VideoImage</c>, and with a bitmap for a program without a GPU.</summary>
internal sealed class GalleryVideo
{
    private readonly XenoAtom.Drawing.Vulkan.VideoImage _video;
    private readonly XenoAtom.Drawing.Metal.VideoImage? _metalVideo;

    public GalleryVideo(Size32 size, in VideoFormat format, Bitmap fallback)
    {
        _video = new(size, format) { Fallback = fallback };
        if (IsForMetal && MetalPresenter.IsSupported)
        {
            _metalVideo = new(size, format) { Fallback = fallback };
        }
    }

    /// <summary>Gets or sets whether the pages are for a renderer of Metal.</summary>
    public static bool IsForMetal { get; set; }

    /// <summary>Gets the image to draw.</summary>
    public ImageSource Image => MetalPresenter.IsSupported && _metalVideo is not null ? _metalVideo : _video;

    /// <summary>Shows a frame.</summary>
    public void SetPlanes(in VideoPlanes planes)
    {
        if (MetalPresenter.IsSupported && _metalVideo is not null)
        {
            _metalVideo.SetPlanes(planes);
            return;
        }
        _video.SetPlanes(planes);
    }
}
