using XenoAtom.Drawing.Benchmarks.Scenes;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>A library that draws the frames of a scene into a texture.</summary>
internal abstract class SceneRenderer : IDisposable
{
    /// <summary>Gets ours for Metal, or nothing on another computer.</summary>
    public static IReadOnlyList<(string Name, Func<GraphicsDevice, SceneRenderer> Create)> AllForMetal { get; } = [.. CreateOursForMetal()];

    /// <summary>Gets all renderers, ours first. Everything that compares renderers takes them from here.</summary>
    public static IReadOnlyList<(string Name, Func<GraphicsDevice, SceneRenderer> Create)> All { get; } =
        [CreateOurs(hasDepth: true), CreateOurs(hasDepth: false), CreateOurs(hasDepth: true, BlendSpace.EncodedSrgb), .. AllForMetal, CreateSkia(samples: 0), CreateSkia(samples: 4), CreateSkia(samples: 1)];

    public abstract string Name { get; }

    /// <summary>Gets whether it mixes linear light. Then the GPU converts each pixel of the target, which takes time.</summary>
    public virtual bool IsLinear => false;

    /// <summary>Gets what a scene is loaded with and draws to.</summary>
    public abstract SceneCanvas Canvas { get; }

    protected abstract GpuClock Clock { get; }

    /// <summary>Creates each renderer that runs with this device. The first one is ours, and must run.</summary>
    /// <param name="device">The device that all of them share, except where Skia only has Metal.</param>
    /// <param name="without">The names of the renderers to leave out.</param>
    /// <param name="reportMissing">Gets a sentence for each renderer that does not run.</param>
    public static SceneRenderer[] CreateAll(GraphicsDevice device, IReadOnlyCollection<string> without, Action<string> reportMissing)
    {
        var renderers = new List<SceneRenderer>();
        foreach (var (name, create) in All.Where(renderer => !without.Contains(renderer.Name)))
        {
            try
            {
                renderers.Add(create(device));
            }
            catch (Exception exception) when (renderers.Count > 0) // Whatever it is, the others can be measured
            {
                reportMissing($"{name} does not run here: {exception.GetBaseException().Message}");
            }
        }
        return [.. renderers];
    }

    /// <summary>Creates ours for Metal.</summary>
    /// <exception cref="PlatformNotSupportedException">This computer has no Metal: <see cref="AllForMetal"/> is empty.</exception>
    public static SceneRenderer CreateForMetal(GraphicsDevice device, BlendSpace blendSpace, BlurQuality blurQuality)
        => MetalSceneRenderer.IsSupported ? new MetalSceneRenderer(device, blendSpace, blurQuality) : throw new PlatformNotSupportedException();

    /// <summary>Records a frame that a scene draws, and submits it.</summary>
    public abstract void Submit(Scene scene, SceneFrame frame);

    /// <summary>Records a frame with a picture, and submits it.</summary>
    public abstract void Submit(object picture, in Matrix3x2F64 matrix);

    /// <summary>Submits a frame of a kind.</summary>
    /// <param name="scene">The scene, loaded with <see cref="Canvas"/>.</param>
    /// <param name="picture">The picture of its first frame.</param>
    /// <param name="kind">What changed since the frame before.</param>
    /// <param name="index">The number of the frame.</param>
    public void Submit(Scene scene, object picture, FrameKind kind, int index)
    {
        if (scene.TryGetFrame(kind, index, out var frame, out var matrix))
        {
            Submit(scene, frame);
        }
        else
        {
            Submit(picture, matrix);
        }
    }

    /// <summary>Waits until the GPU is done.</summary>
    public abstract void Wait();

    /// <summary>Gets how long the GPU works on the frames that a function submits with this renderer, in milliseconds.</summary>
    public double MeasureGpuTime(Action submit)
    {
        var time = Clock.Measure(submit);
        Wait(); // So that Skia sees that its frame is done
        return time;
    }

    /// <summary>Gets how long the GPU works on a picture, in milliseconds.</summary>
    public double MeasureGpuTime(object picture) => MeasureGpuTime(() => Submit(picture, Matrix3x2F64.Identity));

    /// <summary>Gets what was drawn last, with 4 bytes for each pixel.</summary>
    public abstract byte[] ReadPixels();

    /// <summary>Writes what was drawn last.</summary>
    public void Save(string file)
        => File.WriteAllBytes(file, new Bitmap(new(Scene.Width, Scene.Height), BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque, ReadPixels()).Encode(PngEncodeOptions.Default));

    public abstract void Dispose();

    private static (string, Func<GraphicsDevice, SceneRenderer>) CreateOurs(bool hasDepth, BlendSpace blendSpace = BlendSpace.Linear)
        => (VulkanSceneRenderer.GetName(hasDepth, blendSpace), device => new VulkanSceneRenderer(device, hasDepth, blendSpace));

    private static IEnumerable<(string, Func<GraphicsDevice, SceneRenderer>)> CreateOursForMetal()
    {
        if (MetalSceneRenderer.IsSupported)
        {
            foreach (var blendSpace in new[] { BlendSpace.Linear, BlendSpace.EncodedSrgb })
            {
                yield return (MetalSceneRenderer.GetName(blendSpace, BlurQuality.Exact), device => CreateForMetal(device, blendSpace, BlurQuality.Exact));
            }
        }
    }

    private static (string, Func<GraphicsDevice, SceneRenderer>) CreateSkia(int samples) => (SkiaSceneRenderer.GetName(samples), device => new SkiaSceneRenderer(device, samples));
}
