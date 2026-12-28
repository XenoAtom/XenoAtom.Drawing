using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Renderers that keep their pipelines from one test to the next.</summary>
/// <remarks>
/// With a driver that runs on the CPU, the pipelines of a new renderer take longer than all frames of most tests. So a test that only needs a renderer
/// as a tool, or as a reference without a history, rents one: it was trimmed, and it draws with the pipelines that a new one would create, so its next
/// frame has the same pixels as the first one of a new renderer. A test about pipelines, failures, memory or the creation itself, or with a device of
/// its own, creates its renderer.
/// </remarks>
internal static class RendererPool
{
    // Tests with rare formats and modes leave pipelines that few other tests need. A driver that runs on the CPU needs about 14 MB of the normal memory for each
    // of them, does not give it back to the system, and shares 16 GB with other test processes in the CI. So the renderers that wait here have no more than this
    // together, or all of them leave. A test that uses several renderers at once can still have twice as many.
    private const int MaxPipelines = 100;

    private static readonly Dictionary<(int, int, int, bool), Stack<VulkanRenderer>> s_renderers = [];

    /// <summary>Gets a renderer of the device of all tests until the result is disposed. The renderer itself is never disposed by a test.</summary>
    public static Rented Rent(out VulkanRenderer renderer, int minEdgeCapacity = EdgeStore.DefaultMinCapacity, int minAtlasCapacity = AtlasStore.DefaultMinCapacity, int maxTextures = 0, bool filtersInShader = false)
    {
        var key = (minEdgeCapacity, minAtlasCapacity, maxTextures, filtersInShader);
        if (!s_renderers.TryGetValue(key, out var renderers))
        {
            s_renderers.Add(key, renderers = []);
        }
        if (!renderers.TryPop(out renderer!))
        {
            renderer = filtersInShader
                ? new(GpuTarget.Device, minEdgeCapacity, minAtlasCapacity, maxTextures) { HasExactPipelines = true, FiltersInShader = true }
                : new(GpuTarget.Device, minEdgeCapacity, minAtlasCapacity, maxTextures) { HasExactPipelines = true };
        }
        return new(renderer, renderers);
    }

    /// <summary>Disposes all renderers, before their device.</summary>
    public static void Dispose()
    {
        foreach (var renderer in s_renderers.Values.SelectMany(static renderers => renderers))
        {
            renderer.Dispose();
        }
        s_renderers.Clear();
    }

    /// <summary>Gives a renderer back at the end of a test, also of one that has failed.</summary>
    public readonly struct Rented(VulkanRenderer renderer, Stack<VulkanRenderer> renderers) : IDisposable
    {
        public void Dispose()
        {
            var count = renderer.GetPipelineCount();
            if (count + s_renderers.Values.SelectMany(static all => all).Sum(static other => other.GetPipelineCount()) > MaxPipelines)
            {
                foreach (var all in s_renderers.Values)
                {
                    while (all.TryPop(out var other))
                    {
                        other.Dispose();
                    }
                }
                if (count > MaxPipelines)
                {
                    renderer.Dispose();
                    return;
                }
            }

            // What a test can set. The rest is new after Trim, such as the limits of the layers.
            renderer.Trim();
            renderer.MinAreaPixels = FrameBuilder.DefaultMinAreaPixels;
            renderer.MinCommonPixels = null;
            renderer.WaitsForAreas = false;
            renderer.HasExactPipelines = true;
            renderer.MinContent = 0;
            renderer.HasSecondColor = true;
            renderer.ImageStore.TextureCreated = null;
            renderers.Push(renderer);
        }
    }
}
