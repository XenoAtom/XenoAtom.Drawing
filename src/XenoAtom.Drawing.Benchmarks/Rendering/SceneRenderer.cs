using XenoAtom.Drawing.Benchmarks.Scenes;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>A library that draws the frames of a scene into a texture.</summary>
internal abstract class SceneRenderer : IDisposable
{
    public abstract string Name { get; }

    /// <summary>Gets what a scene is loaded with and draws to.</summary>
    public abstract SceneCanvas Canvas { get; }

    protected abstract GpuClock Clock { get; }

    /// <summary>Creates ours, with a depth, without one, and with a target like the one of Skia, and each Skia that runs with this device.</summary>
    /// <param name="device">The device that all of them share, except where Skia only has Metal.</param>
    /// <param name="skiaSamples">What <see cref="SkiaSceneRenderer"/> gets.</param>
    /// <param name="reportMissing">Gets a sentence for each Skia that does not run.</param>
    public static SceneRenderer[] CreateAll(GraphicsDevice device, int[] skiaSamples, Action<string> reportMissing)
    {
        var renderers = new List<SceneRenderer>
        {
            new VulkanSceneRenderer(device, hasDepth: true), new VulkanSceneRenderer(device, hasDepth: false), new VulkanSceneRenderer(device, hasDepth: true, BlendSpace.EncodedSrgb),
        };
        foreach (var samples in skiaSamples)
        {
            try
            {
                renderers.Add(new SkiaSceneRenderer(device, samples));
            }
            catch (Exception exception) // Whatever it is, the others can be measured
            {
                reportMissing($"{SkiaSceneRenderer.GetName(samples)} does not run here: {exception.GetBaseException().Message}");
            }
        }
        return [.. renderers];
    }

    /// <summary>Records a frame that a scene draws, and submits it.</summary>
    public abstract void Submit(Scene scene, SceneFrame frame);

    /// <summary>Records a frame with a picture, and submits it.</summary>
    public abstract void Submit(object picture, in Matrix3x2F64 matrix);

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
}
