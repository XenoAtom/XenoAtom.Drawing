// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using System.Runtime.CompilerServices;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan;

/// <summary>Draws pictures with a <see cref="GraphicsDevice"/>.</summary>
/// <remarks>
/// <para>
/// Keep one renderer for all frames, and the <see cref="GeometryPath"/>, <see cref="Bitmap"/> and <see cref="Picture"/> objects too: what a
/// frame draws again is still on the GPU. A path can also be at another place if it moved by whole pixels. One thread at a time can use a
/// renderer. For many new paths, it takes threads of the thread pool to help.
/// </para>
/// <para>
/// Give the framebuffer a depth target. It is not needed for a right picture, but with it the GPU skips what opaque shapes hide, which can
/// halve its time. The renderer clears it.
/// </para>
/// <para>
/// The color target has a format with sRGB, such as <see cref="PixelFormat.B8_G8_R8_A8_UNorm_SRgb"/>, or one with floats, which get linear
/// light. Other formats with 8, 10 or 16 bits, such as <see cref="PixelFormat.B8_G8_R8_A8_UNorm"/>, get the numbers of sRGB. Because the GPU
/// cannot blend these in linear light, the picture is first drawn into another target, unless <see cref="RenderOptions.BlendSpace"/> says
/// that the numbers themselves are mixed. For a target without floats, the numbers of a color are clipped to the range from 0 to 1 before that.
/// </para>
/// </remarks>
public sealed partial class VulkanRenderer : IDisposable
{
    // What stays on the GPU for later frames, if the last one does not need more: 64 MB.
    internal const int MaxKeptEdges = 1 << 23;

    private const uint NvidiaVendorId = 0x10DE;

    // The second color of a pixel says how much of each color of the target it hides.
    private static readonly BlendStateDescription s_subpixelBlend = new(RgbaFloat.Black, new BlendAttachmentDescription(
        true, BlendFactor.One, BlendFactor.InverseSource1Color, BlendFunction.Add, BlendFactor.One, BlendFactor.InverseSource1Alpha, BlendFunction.Add));

    // What the shaders for shapes read, the ones for seamless layers, and the one that converts a target.
    private static readonly ResourceLayoutElementDescription[] s_resources =
    [
        new("InstanceBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
        new("DrawBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
        new("ClipBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
        new("ShapeBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex | ShaderStages.Fragment),
        new("EdgeBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
        new("Atlas", ResourceKind.TextureReadOnly, ShaderStages.Fragment),
        new("PaintBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
        new("StopBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
    ];

    private static readonly ResourceLayoutElementDescription[] s_seamlessResources =
    [
        new("InstanceBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
        new("DrawBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
        new("ClipBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
        new("ShapeBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
        new("EdgeBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
        new("Atlas", ResourceKind.TextureReadOnly, ShaderStages.Fragment),
        new("PaintBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
        new("StopBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
        new("EntryBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Fragment),
        new("CellBuffer", ResourceKind.StructuredBufferReadOnly, ShaderStages.Vertex),
    ];

    private static readonly ResourceLayoutElementDescription[] s_convertResources = [new("Source", ResourceKind.TextureReadOnly, ShaderStages.Fragment)];

    private readonly GraphicsDevice _device;
    private readonly OwnedObjects _objects = new(); // All that the constructor creates
    private TileCache _cache = new(new TileBatch());
    private FrameBuilder _frame;
    private ListUse _listUse;
    private readonly EdgeStore _edges;
    private readonly AtlasStore? _atlas;
    private readonly Texture _noAtlas;
    private readonly ImageCache _images;
    private readonly FrameSlots _slots = new(); // If no history has read the slots
    private FrameSlots _frameSlots;
    private readonly ImageStore _imageStore;
    private readonly ImageArray _imageArray;
    private readonly Shader[] _shapeShaders;
    private readonly Shader[] _solidShaders;
    private readonly Shader[] _shapeShadersWithImages;
    private readonly Shader[] _solidShadersWithImages;
    private readonly Shader[] _areaShaders;
    private readonly Shader[] _areaShadersWithImages;
    private readonly Shader[] _subpixelShaders = [];
    private readonly Shader[] _subpixelShadersWithImages = [];
    private readonly Shader[] _convertShaders;
    private readonly Shader[] _blendedShaders = [];
    private readonly Shader[] _copyBlendedShaders;
    private readonly Shader[] _filterShaders;
    private readonly Shader[] _filterProgramShaders;
    private readonly Shader[] _filterNeighborsShaders;
    private readonly Shader[] _planeShaders;
    private readonly Shader[] _limitShaders;
    private readonly Shader[] _seamlessShaders;
    private readonly Shader[] _seamlessPlaneShaders;
    private readonly ResourceLayout _layout;
    private readonly ResourceLayout _seamlessLayout;
    private readonly ResourceLayout _convertLayout;
    private readonly Dictionary<(OutputDescription Output, bool HasSubpixels, BlendSpace BlendSpace, bool IsClipped), (PipelineSet<Pipelines> Shapes, PipelineSet<Pipelines> Areas)> _pipelines = [];
    private readonly Dictionary<(OutputDescription Output, bool HasBackground), PipelineSet<Pipeline>> _convertPipelines = [];
    private readonly PipelineSet<Pipelines>?[] _seamlessPipelines = new PipelineSet<Pipelines>?[6]; // BlendSpace x Clipped/Unclipped
    private readonly PipelineSet<Pipelines> _seamlessPlanePipelines;
    private OutputPass? _outputPass;
    private readonly WorkingTargets _targets;
    private readonly CacheBudgets _budgets;
    private readonly LayerTargets _layerTargets;
    private readonly uint _maxBufferSize;
    private readonly int _maxEdges;
    private readonly int _minAtlasCapacity;
    private int _lastNewEdges;
    private long _maxFrameListSize;
    private FrameExtent _lastExtent = FrameExtent.Complete;
    private bool _hasFailed;
    private volatile bool _isDisposed;

    /// <summary>Creates a renderer.</summary>
    /// <param name="device">The device.</param>
    /// <exception cref="ArgumentNullException"><paramref name="device"/> is null.</exception>
    public VulkanRenderer(GraphicsDevice device) : this(device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity)
    {
    }

    /// <summary>Creates a renderer with budgets for its caches.</summary>
    /// <param name="device">The device shared by all targets of this renderer.</param>
    /// <param name="budgets">What to keep between frames. Each unset budget uses the usual limit.</param>
    /// <exception cref="ArgumentNullException"><paramref name="device"/> is null.</exception>
    public VulkanRenderer(GraphicsDevice device, in CacheBudgets budgets)
        : this(device, EdgeStore.DefaultMinCapacity, AtlasStore.DefaultMinCapacity, budgets: budgets)
    {
    }

    /// <summary>Creates a renderer for a test, with little place for edges, for tiles and for images, few textures in a draw call, or small buffers.</summary>
    internal VulkanRenderer(
        GraphicsDevice device, int minEdgeCapacity, int minAtlasCapacity, int maxTextures = 0, uint maxBufferSize = uint.MaxValue, int maxImageSize = int.MaxValue, long maxImageBytes = ImageCache.DefaultMaxBytes, in CacheBudgets budgets = default)
    {
        ArgumentNullException.ThrowIfNull(device);
        _device = device;
        FiltersInShader = device.Adapter.VendorId == NvidiaVendorId;
        _budgets = budgets;
        _frameSlots = _slots;
        _limiter = new();
        _picturePlan = new(_limiter);
        _maxBufferSize = Math.Min(device.Adapter.Limits.MaxStructuredBufferRange, maxBufferSize);
        _maxEdges = (int)(_maxBufferSize / (uint)Unsafe.SizeOf<TileEdge>());
        _minAtlasCapacity = minAtlasCapacity;
        try
        {
            _edges = _objects.Add(new EdgeStore(device, minEdgeCapacity));
            _atlas = AtlasStore.IsSupported(device) ? _objects.Add(new AtlasStore(device, minAtlasCapacity)) : null;
            _cache.ResetAtlas(_atlas is null ? 0 : minAtlasCapacity);
            _noAtlas = _objects.Add(device.CreateTexture(TextureDescription.Texture2D(1, 1, 1, 1, PixelFormat.R8_UNorm, TextureUsage.Sampled)));
            _images = new((int)Math.Min(device.Adapter.Limits.MaxTextureSize, maxImageSize), maxImageBytes, budgets.Images) { MaxPictureSize = (int)Math.Min(device.Adapter.Limits.MaxRenderTargetSize, ushort.MaxValue) };
            _imageStore = _objects.Add(new ImageStore(device));
            _imageArray = _objects.Add(new ImageArray(device, _noAtlas, ResourcesWithImages, maxTextures));
            _frame = new(_cache, _maxBufferSize, _images, _imageArray.MaxTextures, device);
            _shapeShaders = [CreateShader(ShaderStages.Vertex, CompiledShaders.Shaders.Shape_vert), CreateShader(ShaderStages.Fragment, CompiledShaders.Shaders.Shape_frag)];
            _solidShaders = [CreateShader(ShaderStages.Vertex, CompiledShaders.Shaders.Solid_vert), CreateShader(ShaderStages.Fragment, CompiledShaders.Shaders.Solid_frag)];
            _shapeShadersWithImages = [_shapeShaders[0], CreateShader(ShaderStages.Fragment, _imageArray.IsArray ? CompiledShaders.Shaders.ShapeWithImages_frag : CompiledShaders.Shaders.ShapeWithImage_frag)];
            _solidShadersWithImages = [_solidShaders[0], CreateShader(ShaderStages.Fragment, _imageArray.IsArray ? CompiledShaders.Shaders.SolidWithImages_frag : CompiledShaders.Shaders.SolidWithImage_frag)];
            _areaShaders = [_solidShaders[0], CreateShader(ShaderStages.Fragment, CompiledShaders.Shaders.Area_frag)];
            _areaShadersWithImages = [_solidShaders[0], CreateShader(ShaderStages.Fragment, _imageArray.IsArray ? CompiledShaders.Shaders.AreaWithImages_frag : CompiledShaders.Shaders.AreaWithImage_frag)];
            if ((device.Features & GraphicsFeatures.DualSourceBlend) != 0)
            {
                _subpixelShaders = [_shapeShaders[0], CreateShader(ShaderStages.Fragment, CompiledShaders.Shaders.SubpixelShape_frag)];
                _subpixelShadersWithImages = [_shapeShaders[0], CreateShader(ShaderStages.Fragment, _imageArray.IsArray ? CompiledShaders.Shaders.SubpixelShapeWithImages_frag : CompiledShaders.Shaders.SubpixelShapeWithImage_frag)];
                _blendedShaders = [_shapeShaders[0], CreateShader(ShaderStages.Fragment, _imageArray.IsArray ? CompiledShaders.Shaders.BlendedShapeWithImages_frag : CompiledShaders.Shaders.BlendedShapeWithImage_frag)];
            }
            HasSecondColor = true;
            _copyBlendedShaders = [_shapeShaders[0], CreateShader(ShaderStages.Fragment, _imageArray.IsArray ? CompiledShaders.Shaders.CopyBlendedShapeWithImages_frag : CompiledShaders.Shaders.CopyBlendedShapeWithImage_frag)];
            _filterShaders = [_solidShaders[0], CreateShader(ShaderStages.Fragment, _imageArray.IsArray ? CompiledShaders.Shaders.FilterStepWithImages_frag : CompiledShaders.Shaders.FilterStepWithImage_frag)];
            _filterProgramShaders = [_solidShaders[0], CreateShader(ShaderStages.Fragment, _imageArray.IsArray ? CompiledShaders.Shaders.FilterProgramWithImages_frag : CompiledShaders.Shaders.FilterProgramWithImage_frag)];
            _filterNeighborsShaders = [_solidShaders[0], CreateShader(ShaderStages.Fragment, _imageArray.IsArray ? CompiledShaders.Shaders.FilterNeighborsWithImages_frag : CompiledShaders.Shaders.FilterNeighborsWithImage_frag)];
            _planeShaders = [_shapeShaders[0], CreateShader(ShaderStages.Fragment, _imageArray.IsArray ? CompiledShaders.Shaders.PlaneWithImages_frag : CompiledShaders.Shaders.PlaneWithImage_frag)];
            _limitShaders = [_shapeShaders[0], CreateShader(ShaderStages.Fragment, CompiledShaders.Shaders.Limit_frag)];
            _seamlessShaders = [CreateShader(ShaderStages.Vertex, CompiledShaders.Shaders.SeamlessShapes_vert), CreateShader(ShaderStages.Fragment, _imageArray.IsArray ? CompiledShaders.Shaders.SeamlessShapesWithImages_frag : CompiledShaders.Shaders.SeamlessShapesWithImage_frag)];
            _seamlessPlaneShaders = [_seamlessShaders[0], CreateShader(ShaderStages.Fragment, _imageArray.IsArray ? CompiledShaders.Shaders.SeamlessPlaneWithImages_frag : CompiledShaders.Shaders.SeamlessPlaneWithImage_frag)];
            _convertShaders = [CreateShader(ShaderStages.Vertex, CompiledShaders.Shaders.Convert_vert), CreateShader(ShaderStages.Fragment, CompiledShaders.Shaders.Convert_frag)];
            _targets = _objects.Add(new WorkingTargets(device));
            _layerTargets = _objects.Add(new LayerTargets(device));
            _pictureTargets = _objects.Add(new LayerTargets(device));
            _planeTargets = _objects.Add(new PlaneTargets(device));
            _pictureCommands = _objects.Add(device.CreateCommandBuffer());
            _seamlessLayout = CreateLayout(s_seamlessResources);
            _layout = CreateLayout(s_resources);
            _convertLayout = CreateLayout(s_convertResources);
            _filterPipelines = new(CreateFilterPipeline, CountOfFilterPipelines);
            _seamlessPlanePipelines = new(index => CreateSeamlessPlanePipeline(index != 0), 2);
        }
        catch
        {
            _objects.Dispose();
            throw;
        }

        Shader CreateShader(ShaderStages stage, CompiledShaders.CompressedShader code) => _objects.Add(device.CreateShader(new ShaderDescription(stage, code.Decompress())));

        ResourceLayout CreateLayout(ResourceLayoutElementDescription[] elements) => _objects.Add(device.CreateResourceLayout(new ResourceLayoutDescription(elements)));
    }

    /// <summary>Gets what the pipelines with an <see cref="ImageArray"/> have besides, for each kind of them.</summary>
    internal static ResourceLayoutElementDescription[][] ResourcesWithImages { get; } = [[.. s_resources, .. s_convertResources], s_seamlessResources];

    /// <summary>Gets the number of tiles in the atlas.</summary>
    internal int AtlasCount => _cache.AtlasCount;

    /// <summary>Gets whether some tiles come from their edges in each frame, because the atlas has no slot for them.</summary>
    internal bool IsAtlasFull => _cache.IsAtlasFull;

    /// <summary>Gets how many slots of the atlas are taken, by tiles and by glyphs.</summary>
    internal int AtlasTaken => _cache.AtlasTaken;

    /// <summary>Gets for how many shapes and glyphs there are tiles.</summary>
    internal int TileCount => _cache.Count;

    /// <summary>Gets how many edges the last frame has added.</summary>
    internal int NewEdgeCount => _lastNewEdges;

    /// <summary>Gets for how many edges the buffer on the GPU has a place.</summary>
    internal int EdgeCapacity => _edges.Capacity;

    /// <summary>Gets the number of draw calls that the last frame needed for its images, for each of the two kinds of instances.</summary>
    internal int BatchCount => _frame.Images.Batches.Length;

    /// <summary>Gets the passes of the last frame.</summary>
    internal LayerPlan Layers => _frame.Layers;

    /// <inheritdoc cref="FrameBuilder.MinAreaPixels"/>
    internal long? MinAreaPixels
    {
        get => _frame.MinAreaPixels;
        set => _frame.MinAreaPixels = value;
    }

    /// <summary>Gets or sets an optional cap on the shared layer and plane pixel budget per frame, for tests.</summary>
    internal long? MaxLayerPixels { get; set; }

    /// <summary>
    /// Gets or sets how many pixels common shapes beside rare ones, between two effects or inside of a clip need for a draw call of their own, or
    /// <see langword="null"/> for the limits of <see cref="InstanceRuns"/>. Tests have others, and then each group of shapes in a clip has a draw call of its own.
    /// </summary>
    internal long? MinCommonPixels { get; set; }

    /// <summary>Gets or sets whether a frame waits for the pipelines of large areas. Tests need them in the first one.</summary>
    internal bool WaitsForAreas { get; set; }

    /// <summary>
    /// Gets or sets whether a frame only draws with the pipelines that it would create as the first one, and not with others that can draw more. So tests
    /// that share a renderer get the same pixels, to the last bit of a float, whatever it has drawn before. As in a first frame, large areas then only have
    /// their pipelines with <see cref="WaitsForAreas"/>.
    /// </summary>
    internal bool HasExactPipelines { get; set; }

    /// <summary>
    /// Gets whether the shader mixes the four pixels around a place in an image, and not the texture unit. The first pipeline needs it.
    /// </summary>
    /// <remarks>
    /// The texture unit of an NVIDIA GeForce RTX 4070 loses the light of a pixel with a small share beside a bright one: up to 0.008 of 1, so a dark pixel can
    /// become darker than all four. The largest error of an AMD Radeon RX 7600 XT is 0.0005, and the one of an Apple M4 Pro 0.0003. The benchmark
    /// <c>sampler</c> measures it. For a filtered image, the shader takes up to a third longer on the two cards, and up to twice as long on the Mac. So other GPUs
    /// keep their texture unit.
    /// </remarks>
    internal bool FiltersInShader { get; init; }

    /// <summary>Gets how often the last frame began to draw into another target, without the conversion at its end.</summary>
    internal int TargetChanges { get; private set; }

    /// <summary>Gets how often the last frame has changed the pipeline for its shapes.</summary>
    internal int PipelineChanges { get; private set; }

    /// <summary>Gets or sets what the pipelines of each frame can draw at least, as a number of <c>FrameContent</c>. Tests compare them.</summary>
    internal int MinContent { get; set; }

    /// <summary>Gets the lists of the seamless layers.</summary>
    internal CellLists Lists => _frame.Lists;

    /// <summary>Gets how often the lists were made. They stay as long as nothing in them changes.</summary>
    internal int ListsCount => _frame.ListsCount;

    /// <summary>Gets the number of textures for layers.</summary>
    internal int LayerTargetCount => _layerTargets.Count;

    /// <summary>Gets the textures with the images.</summary>
    internal ImageStore ImageStore => _imageStore;

    /// <summary>Gets the images that have textures.</summary>
    internal ImageCache ImageCache => _images;

    /// <summary>Gets the number of pipelines, or of pairs with the one for opaque shapes. All of them stay until the renderer is disposed.</summary>
    internal int GetPipelineCount()
    {
        var count = _filterPipelines.ItemCount + _imageStore.VideoPipelines.ItemCount + (_outputPass?.PipelineCount ?? 0);
        foreach (var pipelines in (IEnumerable<PipelineSet<Pipeline>>)[.. _convertPipelines.Values, .. _blendPipelines.Values, .. _limitPipelines.Values])
        {
            count += pipelines.ItemCount;
        }
        foreach (var (shapes, areas) in _pipelines.Values)
        {
            count += shapes.ItemCount + areas.ItemCount;
        }
        foreach (var shapes in _seamlessPipelines)
        {
            count += shapes?.ItemCount ?? 0;
        }
        count += _seamlessPlanePipelines.ItemCount;
        return count;
    }

    /// <summary>Records the commands that draw a picture into a framebuffer.</summary>
    /// <remarks>
    /// <para>
    /// The command buffer can be submitted later, more than once, or never, also after the renderer is disposed. Only what the renderer
    /// prepares for its tiles and images is submitted at once, with commands of its own.
    /// </para>
    /// <para>
    /// The pixels of a <see cref="WritableBitmap"/> are the ones that it has now. If another thread writes to it, this call waits.
    /// </para>
    /// <para>
    /// If the picture draws something or has a <see cref="RenderOptions.Background"/>, the command buffer has the framebuffer afterwards, with the
    /// viewport, the scissor and the render area of all its pixels, but another pipeline and other resources than before.
    /// </para>
    /// <para>
    /// With a <see cref="RenderOptions.Area"/>, the pixels in it are the same as after a frame without it, and the others keep what they have. The
    /// framebuffer must still have the pixels of an earlier frame: an image of a swapchain has the ones of the last time when it was shown.
    /// </para>
    /// </remarks>
    /// <param name="commands">The command buffer, which is recording.</param>
    /// <param name="framebuffer">Where to draw.</param>
    /// <param name="picture">What to draw.</param>
    /// <param name="options">How to draw it.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// The framebuffer does not have exactly one color target, or this has several samples or a format that is not supported. Or the picture has a
    /// <see cref="TextureImage"/> with this target. Or the options have an area without a background, or conflict with <see cref="RenderOptions.ContinuesTarget"/>.
    /// This option needs a sampleable 2D texture with one layer and one level, in its own format, which mixes in the given blend space.
    /// </exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">A command cannot be recorded, or the device fails.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer or an argument is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public RenderResult Render(CommandBuffer commands, Framebuffer framebuffer, Picture picture, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return Render(commands, framebuffer, picture.Content, options, options.GetSlots(picture));
    }

    /// <summary>Records the commands that draw what is in a recorder into a framebuffer.</summary>
    /// <inheritdoc cref="Render(CommandBuffer, Framebuffer, Picture, in RenderOptions)" path="/remarks" />
    /// <param name="commands">The command buffer, which is recording.</param>
    /// <param name="framebuffer">Where to draw.</param>
    /// <param name="recorder">What to draw. It can record again after this call.</param>
    /// <param name="options">How to draw it.</param>
    /// <returns>Whether everything was drawn, and with full quality, or which limits were reached.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// The framebuffer does not have exactly one color target, or this has several samples or a format that is not supported. Or the picture has a
    /// <see cref="TextureImage"/> with this target. Or the options have an area without a background, or conflict with <see cref="RenderOptions.ContinuesTarget"/>.
    /// This option needs a sampleable 2D texture with one layer and one level, in its own format, which mixes in the given blend space.
    /// </exception>
    /// <exception cref="InvalidOperationException">This thread reads or writes a <see cref="WritableBitmap"/> of the picture, whose pixels have changed.</exception>
    /// <exception cref="GraphicsException">A command cannot be recorded, or the device fails.</exception>
    /// <exception cref="NotSupportedException">The picture has a <see cref="TextureImage"/> of another device, without a <see cref="TextureImage.Fallback"/>.</exception>
    /// <exception cref="ObjectDisposedException">
    /// The renderer or an argument is disposed, or the texture of a <see cref="TextureImage"/> without a <see cref="TextureImage.Fallback"/>.
    /// </exception>
    public RenderResult Render(CommandBuffer commands, Framebuffer framebuffer, PictureRecorder recorder, in RenderOptions options)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        return Render(commands, framebuffer, recorder.Content, options, options.GetSlots(recorder));
    }

    /// <summary>Frees the memory that the next frame can get again: tiles, images, layers and lists. The pipelines stay.</summary>
    /// <remarks>
    /// <para>
    /// Call it when the window is hidden or minimized, or when the system asks for memory. A renderer only looks for old things when it draws, so
    /// without this call, it keeps what the last frames had. Complete frames at full quality have the same pixels after a trim.
    /// The next frame takes as long as a first one, except for the pipelines.
    /// </para>
    /// <para>
    /// The GPU can still draw the frames before: what they need goes when they are done. A command buffer can be submitted again, so it also
    /// keeps what its recording needs, until the next <see cref="CommandBuffer.Begin()"/>. Call <see cref="CommandBuffer.Reset"/> on the ones of
    /// the last frames to free this too.
    /// </para>
    /// </remarks>
    /// <exception cref="GraphicsException">The device fails, or has no memory for the small buffers that the renderer always has. It can still draw.</exception>
    /// <exception cref="ObjectDisposedException">The renderer is disposed.</exception>
    public void Trim()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        _hasFailed = true; // If a buffer cannot be created, the next frame begins with others
        _targets.Clear();
        _layerTargets.Clear();
        TrimPictures();
        TrimPlanes();
        _images.Clear();
        ImageStore.DisposeOldPages(_images);
        _imageStore.Trim();
        TrimShapes();
        _hasFailed = false;
    }

    private void TrimShapes()
    {
        _removedShapes += _cache.RemovedCount + _cache.Count + _cache.ImageCount + _cache.Paintings.RemovedCount + _cache.Paintings.Count;
        _cache = new(new TileBatch());
        _cache.ResetAtlas(_atlas is null ? 0 : _minAtlasCapacity);
        _frame = CreateFrame();
        (_listUse, _maxFrameListSize, _lastNewEdges, _lastExtent) = (default, 0, 0, FrameExtent.Complete);
        _edges.Trim();
        _atlas?.Trim(_minAtlasCapacity);
    }

    /// <summary>Gets the bytes of cached tiles, clip grids and their edge buffers.</summary>
    private long TileBytes => _cache.TileBytes + _edges.GetBytes(_cache.EdgeCount);

    /// <summary>Gets the bytes of cached glyphs and coverage in the atlas.</summary>
    private long AtlasBytes => _cache.GlyphBytes + (_atlas?.GetBytes(_cache.AtlasTaken, _minAtlasCapacity) ?? 0);

    /// <summary>Gets the total bytes kept for shapes and text.</summary>
    internal long CachedShapeBytes => TileBytes + AtlasBytes + _cache.Paintings.Size + _frame.RunBytes + _frame.CellBytes;

    // These are the default proportions of edges, atlas, paintings, runs and seamless lists (64, 16, 64, 32 and 32 MiB).
    private void KeepShapes(long bytes)
    {
        var excess = CachedShapeBytes - bytes;
        if (excess <= 0)
        {
            return;
        }
        excess = _edges.ReleaseSpares(excess);
        if (_atlas is not null)
        {
            excess = _atlas.ReleaseSpares(excess);
        }
        if (excess <= 0)
        {
            return;
        }
        var share = bytes / 13;
        if (TileBytes > 4 * share || AtlasBytes > share)
        {
            // Runs refer to atlas slots, and tiles and clips refer to locations in the edge buffer.
            TrimShapes();
            return;
        }
        _cache.Paintings.TrimTo(4 * share);
        if (_frame.RunBytes > 2 * share)
        {
            _frame.FreeRuns();
        }
        if (_frame.CellBytes > 2 * share)
        {
            _frame.FreeLists();
        }
    }

    // Only the outer frame can release targets. A picture or plane can still be using them during a nested draw.
    private void KeepLayers(long bytes)
    {
        var left = _layerTargets.TrimTo(bytes);
        left = _planeTargets.TrimTo(left);
        left = _pictureTargets.TrimTo(left);
        _targets.TrimTo(left);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }
        _isDisposed = true;
        foreach (var (shapes, areas) in _pipelines.Values)
        {
            shapes.Stop(); // All of them, before one waits
            areas.Stop();
        }
        foreach (var shapes in _seamlessPipelines)
        {
            shapes?.Stop();
        }
        foreach (var (shapes, areas) in _pipelines.Values)
        {
            shapes.Dispose();
            areas.Dispose();
        }
        _pipelines.Clear();
        foreach (ref var shapes in _seamlessPipelines.AsSpan())
        {
            shapes?.Dispose();
            shapes = null;
        }
        _filterPipelines.Dispose();
        _seamlessPlanePipelines.Dispose();
        foreach (var pipelines in (IEnumerable<PipelineSet<Pipeline>>)[.. _convertPipelines.Values, .. _blendPipelines.Values, .. _limitPipelines.Values])
        {
            pipelines.Dispose();
        }
        _convertPipelines.Clear();
        _outputPass?.Dispose();
        _outputPass = null;
        _blendPipelines.Clear();
        _limitPipelines.Clear();
        _images.Clear();
        ImageStore.DisposeOldPages(_images);
        _objects.Dispose();
    }

    internal RenderResult Render(CommandBuffer commands, Framebuffer framebuffer, in PictureContent content, in RenderOptions options, FrameSlots? slots, SurfaceOptions? surface = null)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(framebuffer);
        _frameSlots = slots ?? _slots;
        try
        {
            // Pictures with a limit are cut first, and nothing else in here sees more than what is left of them.
            return (content.Effects & PictureEffects.HasLimits) == 0
                ? Render(commands, framebuffer, content, options, surface)
                : Render(commands, framebuffer, _limiter.Limit(content, options.Transform, new((int)framebuffer.Width, (int)framebuffer.Height), _frameSlots), options, surface);
        }
        finally
        {
            // The GPU has its own copies of the images.
            _limiter.Clear();
            _slots.Clear();
            _frameSlots = _frame.Slots = _slots;
        }
    }

    private RenderResult Render(CommandBuffer commands, Framebuffer framebuffer, in PictureContent content, in RenderOptions options, SurfaceOptions? surface)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        var target = framebuffer.OutputDescription;
        var blends = (content.Effects & PictureEffects.Blends) != 0;
        var plan = GetPlan(target, options, blends, surface, nameof(framebuffer));
        if (options.ContinuesTarget)
        {
            plan.CheckContinuation(framebuffer);
        }
        _lastTarget = (target, new() { BlendSpace = options.BlendSpace, SubpixelOrder = options.SubpixelOrder, Background = options.Background, ContinuesTarget = options.ContinuesTarget, IsPrecise = options.IsPrecise, BlurQuality = options.BlurQuality, Output = options.Output }, surface);

        var view = new Rect32(0, 0, (int)framebuffer.Width, (int)framebuffer.Height);
        var area = options.ContinuesTarget && blends ? content.GetWrites(options.Transform, view) : options.Area.Intersect(view);
        BeginCounting(content, options, area, view);
        if (area.IsEmpty)
        {
            _counters?.Complete(DrawCalls, _cache);
            EndCounting();
            return options.ContinuesTarget ? default(RenderResult).Add(content.Effects) : default;
        }
        var isComplete = IsEverything(area, view);

        // A backdrop also reads what is around the area. That is drawn again, but it does not get to the target.
        var areaToDraw = isComplete ? area : BackdropArea.GetAreaToDraw(content, options.Transform, area, view, blurQuality: options.BlurQuality);

        // A caret on a glass panel draws the whole panel again, but this is still a small area.
        var extent = options.GetExtent(area, view.Size, IsEverything(areaToDraw, view));

        // After an exception, nobody knows what is on the GPU.
        var hasFailed = _hasFailed;
        _hasFailed = true;
        if (hasFailed)
        {
            ForgetTiles();
            _images.Clear();
            ImageStore.DisposeOldPages(_images);
        }
        // Account for the previous frame before pictures and planes contribute to this one.
        if (_listUse.EndFrame(_maxFrameListSize, _lastExtent))
        {
            _frame = CreateFrame();
        }
        (_maxFrameListSize, _lastExtent) = (0, extent);
        _edges.BeginFrame(extent);
        _atlas?.BeginFrame(extent);
        _targets.BeginFrame(extent);
        _layerTargets.BeginFrame(extent);
        _pictureTargets.BeginFrame(extent);
        _planeTargets.BeginFrame(extent);
        _preparedPlanes.Clear();
        _nextPlaneTargetId = 0;
        _images.BeginFrame();
        PictureDraws = 0;
        PlaneDraws = 0;
        if (MeasuresGpuTime)
        {
            _gpuTimer!.Begin(commands, FrameNumber);
        }
        if (content.HasLiveImages)
        {
            DrawPictures(commands, framebuffer, content, view, areaToDraw, options, plan.EffectiveHeadroom);
        }
        var planeTargetId = 0;
        var maxLayerPixels = MaxLayerPixels ?? -1L;
        if ((content.Effects & PictureEffects.HasPlanes) != 0)
        {
            var pixelsLeft = MaxLayerPixels ?? LayerPlan.GetMaxPixels(view.Size);
            planeTargetId = PreparePlanes(commands, framebuffer, content, view, areaToDraw, options, plan.IsClipped, plan.EffectiveHeadroom, ref pixelsLeft);
            maxLayerPixels = pixelsLeft;
        }

        // The working target always has a depth, because it makes a frame faster.
        var workingTarget = plan.WorkingFormat is { } format ? _targets.Get(framebuffer.Width, framebuffer.Height, format) : null;
        var result = DrawFrame(commands, new(framebuffer, workingTarget, view, plan, extent, framebuffer, planeTargetId, maxLayerPixels), content, options, area, areaToDraw);
        if (MeasuresGpuTime)
        {
            _gpuTimer!.End(commands);
        }
        _counters?.Complete(DrawCalls, _cache);
        if (_budgets.Images.HasValue)
        {
            _images.TrimToBudget();
            ImageStore.DisposeOldPages(_images);
        }
        if (_budgets.Shapes is { } shapes)
        {
            KeepShapes(shapes);
        }
        if (_budgets.Layers is { } layers)
        {
            KeepLayers(layers);
        }
        EndCounting();
        _hasFailed = false;
        return result;
    }

    // Draws a frame, or a part drawn for it (a picture image or a plane page).
    private RenderResult DrawFrame(CommandBuffer commands, in FrameTarget frameTarget, in PictureContent content, in RenderOptions options, PixelArea area, PixelArea areaToDraw)
    {
        try
        {
            return DrawFrameCore(commands, frameTarget, content, options, area, areaToDraw);
        }
        finally
        {
            // All passes that read targets from _layerTargets have been recorded onto commands inside DrawFrameCore.
            _layerTargets.ReleaseTaken();
            _maxFrameListSize = Math.Max(_maxFrameListSize, _frame.ListSize);
            _frame.PreparedPlanes = null;
            _frame.PlaneTargetId = 0;
            _frame.MaxLayerPixels = -1;
        }
    }

    private RenderResult DrawFrameCore(CommandBuffer commands, in FrameTarget frameTarget, in PictureContent content, in RenderOptions options, PixelArea area, PixelArea areaToDraw)
    {
        var (framebuffer, workingTarget, view, plan, extent, _, planeTargetId, maxLayerPixels, hasSharpEdges, isPartOfFrame) = frameTarget;
        var target = framebuffer.OutputDescription;
        var isComplete = IsEverything(area, view);
        _frame.Slots = _frameSlots;
        _frame.PreparedPlanes = planeTargetId != 0 && (_preparedPlanes.Count > 0 || _preparedPlanes.OmittedBy != RenderLimitKinds.None) ? _preparedPlanes : null;
        _frame.PlaneTargetId = planeTargetId;
        _frame.MaxLayerPixels = maxLayerPixels;
        if (!isPartOfFrame)
        {
            _frame.BeginFrame(extent);
        }

        var output = workingTarget?.Framebuffer.OutputDescription ?? target;
        var (depthScale, maxDraws) = output.DepthAttachment switch
        {
            null => (0, 0),
            { Format: PixelFormat.R16_UNorm } => (1f / ushort.MaxValue, ushort.MaxValue - 1),
            _ => (1f / GpuInstance.MaxDraws, GpuInstance.MaxDraws / 2),
        };

        var hasSubpixels = HasSubpixels(options, plan);
        var text = new TextOptions(options.TextWeightCorrection, new(hasSubpixels ? options.TextOrder : SubpixelOrder.None, options.IsSmallTextFitted));
        var blurQuality = options.BlurQuality;

        // It replaces what is in the target: at the beginning, by the clear of the pass or as a part of the picture, or in the conversion.
        Vector4? background = options.Background is { } color ? FrameBuilder.GetValues(color, plan.BlendSpace, plan.IsClipped) : null;
        var skipsFirst = false;
        if (workingTarget is null)
        {
            // A first shape that hides the whole target takes its place, if no pixel can show it. In a working target it stays a shape, because the
            // modes see it.
            var formatOfTarget = target.ColorAttachments[0].Format;
            if (PictureBackground.Find(content, options.Transform, view) is { } ownColor
                && FrameBuilder.GetValues(ownColor, plan.BlendSpace, plan.IsClipped) is var ownValues && TargetPlan.IsRoundedAlike(ownValues, formatOfTarget))
            {
                (background, skipsFirst) = (ownValues, true);
            }
            background = background is { } values ? TargetPlan.Round(values, formatOfTarget) : null;
        }
        var backgroundOfPicture = isComplete || workingTarget is not null ? null : background;

        _images.BeginFrame(isPart: true);
        // Release views of application textures even if the build fails. Photos can still give their textures to this frame.
        ImageStore.DisposeOldPages(_images, keepPhotos: true);
        MakeRoomForEdges(extent, isPartOfFrame);
        MakeRoomInAtlas();
        _frame.Layers.ContinuesTarget = options.ContinuesTarget && (content.Effects & PictureEffects.Blends) != 0;
        _frame.Layers.FramePage.Target = workingTarget;
        Build(content, options.Transform, hasDepth: maxDraws > 0);
        while (_cache.LacksSubpixels && TryMakeRoomForSubpixels())
        {
            Build(content, options.Transform, hasDepth: maxDraws > 0);
        }
        if (_frame.Draws.Count > maxDraws && maxDraws > 0)
        {
            // Two draws would have the same depth.
            depthScale = 0;
            Build(content, options.Transform, hasDepth: false);
        }
        if (_cache.EdgeCount + (long)_cache.NewEdges.Length > _maxEdges)
        {
            // All others must leave.
            ForgetTiles();
            Build(content, options.Transform, hasDepth: depthScale > 0);
        }
        _images.EndFrame(!isPartOfFrame);
        for (var failures = (0, 0, false); ;)
        {
            _imageStore.Upload(_images, commands, isPicture: commands == _pictureCommands);
            if (_frame.HasVideos)
            {
                _imageStore.PrepareVideos(_images, _frameSlots, commands.CurrentRecording);
            }
            var newFailures = (_images.FailedImages, _images.FailedWindows, _images.HasFailedLevels);
            if (newFailures == failures)
            {
                break;
            }

            // There is no memory for some, so the frame is drawn without them, or without their smaller levels. A part of a large image comes from a smaller copy.
            // This can leave room for another draw of a video, which needs more levels of it.
            failures = newFailures;
            Build(content, options.Transform, hasDepth: depthScale > 0);
        }
        _frame.Layers.Complete(_frame.Draws.Count, _frame);
        if (!_layerTargets.TryTakeAll(_frame.Layers, new(view.Width, view.Height)))
        {
            _frame.RemoveLayersWithoutTarget();
        }
        _frame.CompleteImages();
        _frame.CompleteDraws(MinCommonPixels ?? InstanceRuns.MinCommonPixels, MinCommonPixels is null ? InstanceRuns.MaxSeparateGroups : int.MaxValue);
        ThrowIfTargetIsAnImage(frameTarget.TargetOfCaller);
        UploadEdges();
        if (_frame.Draws.Count > 0 || background is not null)
        {
            _edges.AddReader(commands.CurrentRecording);
            _atlas?.AddReader(commands.CurrentRecording);
            if (_frame.HasVideos)
            {
                _imageStore.RecordVideos(_images, _frameSlots, commands);
            }
            _imageStore.AddReader(_images, commands.CurrentRecording);
            if (workingTarget is null)
            {
                Draw(commands, framebuffer, area, depthScale, hasSubpixels, isComplete && background is { } cleared ? new(cleared) : null);
            }
            else if (_frame.Layers.ContinuesTarget)
            {
                // A backdrop can read more than the recording changes. Bring only the writes back, replacing even transparent pixels.
                CopyTarget(commands, framebuffer.ColorTargets[0].Target, workingTarget.Framebuffer, areaToDraw);
                Draw(commands, workingTarget.Framebuffer, areaToDraw, depthScale, hasSubpixels: false, null, plan.KeepsAlpha);
                CopyTarget(commands, workingTarget.Texture, framebuffer, area);
            }
            else
            {
                Draw(commands, workingTarget.Framebuffer, areaToDraw, depthScale, hasSubpixels: false, default(RgbaFloat));
                if (plan.UsesOutputPass)
                {
                    var pipeline = GetOutputPass().GetPass(framebuffer.OutputDescription, plan, options, background, out var constants);
                    DrawLastPass(commands, workingTarget.Texture, framebuffer, area, pipeline, constants, background is not null);
                }
                else
                {
                    Convert(commands, workingTarget.Texture, framebuffer, area, plan.Conversion, background);
                }
            }
            if (!isComplete)
            {
                commands.SetFullScissorRects();
                commands.SetRenderArea(0, 0, framebuffer.Width, framebuffer.Height);
            }
            if (!_device.IsClipSpaceYInverted)
            {
                commands.SetFullViewports(); // The one of the caller has the direction of the device
            }
        }
        _counters?.Add(_frame);
        return _frame.GetResult().Add(content.Effects);

        void Build(in PictureContent content, in Matrix3x2F64 matrix, bool hasDepth)
        {
            try
            {
                _frame.Build(content, matrix, view, hasDepth, plan.BlendSpace, plan.IsClipped, plan.DitheredBits, text, areaToDraw, backgroundOfPicture, skipsFirst, plan.EffectiveHeadroom, hasSharpEdges, blurQuality);
            }
            catch
            {
                // A glyph source can throw before the batch runs. Release the fonts of its queued jobs even if there is no next frame.
                _cache.Clear();
                throw;
            }
        }
    }

    private static bool IsEverything(in PixelArea pixels, Rect32 view) => pixels.Count == 1 && pixels[0] == view;

    // Another one, whose lists are empty.
    private FrameBuilder CreateFrame() => new(_cache, _maxBufferSize, _images, _imageArray.MaxTextures, _device) { HasSecondColor = HasSecondColor, MinAreaPixels = MinAreaPixels };

    private void ThrowIfTargetIsAnImage(Framebuffer framebuffer)
    {
        foreach (var page in _frame.Images.Pages)
        {
            if (page is ImagePage { ApplicationTexture: { } texture } && texture == framebuffer.ColorTargets[0].Target)
            {
                throw new ArgumentException("The picture shows the texture into which it is drawn.", nameof(framebuffer));
            }
        }
    }

    // Before a frame, while no instance of it has the place of an edge.
    private void MakeRoomForEdges(FrameExtent extent, bool isPartOfFrame)
    {
        if ((!isPartOfFrame && _cache.BeginFrame(extent)) || _cache.EdgeCount + (long)_lastNewEdges > _edges.Capacity)
        {
            var copies = _cache.Compact(MaxKeptEdges);
            var count = (long)_cache.EdgeCount + _lastNewEdges;
            _edges.Replace((int)Math.Min(Math.Max(count, Math.Min(count * 4, MaxKeptEdges)), _maxEdges), copies);
        }
    }

    private void MakeRoomInAtlas()
    {
        if (_atlas is not null)
        {
            if (_cache.NeedsNewAtlas(_minAtlasCapacity, out var capacity))
            {
                ReplaceAtlas(capacity);
            }
        }
        else if (_cache.IsAtlasCounted)
        {
            _cache.ResetAtlas(0);
        }
    }

    // A glyph with a coverage for each color is gray without an image. The next frames can draw other areas, so it needs one in this frame.
    private bool TryMakeRoomForSubpixels()
    {
        // Even the largest atlas can be full of glyphs from other areas. Try it empty once, but not again in this frame.
        if (_atlas is null || (_cache.IsAtlasNew && _cache.AtlasCapacity == AtlasStore.MaxCapacity))
        {
            return false;
        }
        var capacity = _cache.CanAtlasStartAgain ? _cache.AtlasCapacity : Math.Min(_cache.AtlasCapacity * 2, AtlasStore.MaxCapacity);
        ReplaceAtlas(capacity);
        return true;
    }

    private void ReplaceAtlas(int capacity)
    {
        _atlas!.Replace(capacity);
        _cache.ResetAtlas(capacity);
    }

    /// <summary>Draws the next frame from the edges of its paths, as the first one.</summary>
    internal void ForgetTiles()
    {
        _cache.Clear();
        _edges.Replace(_edges.Capacity, []);
        _atlas?.Replace(_cache.AtlasCapacity);
    }

    private void UploadEdges()
    {
        var newEdges = _cache.NewEdges;
        var count = _cache.EdgeCount + newEdges.Length;
        if (count > _edges.Capacity)
        {
            // The instances of this frame have the places of the edges, so all of them stay where they are.
            _edges.Replace(count, _cache.EdgeCount == 0 ? [] : [new(0, 0, _cache.EdgeCount)]);
        }
        _edges.Upload(_cache.EdgeCount, newEdges);
        _lastNewEdges = newEdges.Length;
        _cache.OnUploaded();
        if (!_cache.NewAtlasTiles.IsEmpty)
        {
            _atlas!.Write(_cache.NewAtlasTiles, _edges);
            _cache.OnAtlasWritten();
        }
    }

    // Draws the pages with the layers, and an area of the target of the frame. This is the last one. Without a color, it keeps its pixels.
    private void Draw(CommandBuffer commands, Framebuffer framebuffer, PixelArea area, float depthScale, bool hasSubpixels, RgbaFloat? background, bool keepsAlpha = false)
    {
        BindableResource draws = Write(_frame.Draws.AsSpan()), clips = Write(_frame.Clips.AsSpan()), shapes = Write(_frame.Shapes.AsSpan()), paints = Write<GpuPaint>(_frame.Paints.Paints), stops = Write(_frame.Paints.Stops.AsSpan());
        BindableResource? entries = null, cells = null;
        var passes = _frame.Layers.Passes;
        (TargetChanges, PipelineChanges) = (0, 0);
        _frame.AddLists();
        for (var i = 0; i < passes.Length; i++)
        {
            // All of them before the first command: if one cannot be created, there is no half frame.
            ref readonly var pass = ref passes[i];
            if (GetTarget(pass) is not { } target)
            {
                continue;
            }
            if (pass.IsSeamless)
            {
                GetSeamlessPipeline(pass);
            }
            else
            {
                var uses = _frame.Layers.GetUses(pass);
                foreach (ref readonly var use in uses)
                {
                    if (use.Way == BlendWay.Effect
                        || (use.Way == BlendWay.Area && GetContentOfArea(_frame.Draws[use.FirstDraw].Color) is AreaContent.Shadow or AreaContent.InnerShadow))
                    {
                        GetPipelineOfEffects(pass, target, hasSubpixels && pass.Page is null); // The first frame then has the same one for its shapes
                        break;
                    }
                }
                if (_frame.HasRareDraws(pass))
                {
                    GetPipelinesOfRareShapes(pass, target, hasSubpixels && pass.Page is null); // For the first frame, the same is true
                }
                if (_frame.HasClipDraws(pass))
                {
                    GetPipelinesOfClips(pass, target, hasSubpixels && pass.Page is null);
                }
                GetPipelinesOfPass(pass, target, hasSubpixels && pass.Page is null);
                foreach (ref readonly var use in uses)
                {
                    if (use.Way is BlendWay.Area or BlendWay.Effect)
                    {
                        continue;
                    }
                    GetBlendPipeline(use, target.OutputDescription, keepsAlpha && pass.Page is null, GetMixing(pass).BlendSpace.IsDisplayP3());
                    if (use.Mode == BlendMode.Plus)
                    {
                        GetLimitPipeline(target.OutputDescription);
                    }
                }
            }
        }
        for (var i = 0; i < passes.Length; i++)
        {
            ref readonly var pass = ref passes[i];
            if (GetTarget(pass) is not { } target)
            {
                continue;
            }
            var isFirst = _frame.Layers.IsFirst(i);
            if (pass.IsSeamless)
            {
                DrawSeamlessPass(pass, target, isFirst ? default(RgbaFloat) : null);
                continue;
            }
            if (!isFirst)
            {
                CopyPixels(commands, target.ColorTargets[0].Target, _frame.Layers.GetUses(pass));
            }
            if (pass.Page is null)
            {
                DrawPass(pass, target, depthScale, hasSubpixels, isFirst ? background : null);
            }
            else
            {
                DrawPass(pass, target, target.OutputDescription.DepthAttachment is not null ? 1f / GpuInstance.MaxDraws : 0f, hasSubpixels: false, isFirst ? default(RgbaFloat) : null);
            }
        }

        // Null for a page without memory.
        Framebuffer? GetTarget(in LayerPass pass) => pass.Page is null ? framebuffer : pass.Page.Target?.Framebuffer;

        // The color replaces what is in the target. Returns the pixels that the pass can change.
        PixelArea BeginPass(in LayerPass pass, Framebuffer target, RgbaFloat? color)
        {
            TargetChanges++;
            var areaOfPass = pass.Page is null ? area : new Rect32(0, 0, (int)target.Width, (int)target.Height);
            commands.SetFramebuffer(target);
            SetRenderArea(commands, target, areaOfPass);
            if (color is { } value)
            {
                commands.ClearColorTarget(0, value);
            }
            SetViewport(commands, target);
            commands.SetFullScissorRects();
            if (target.OutputDescription.DepthAttachment is not null)
            {
                commands.ClearDepthStencil(0);
            }
            return areaOfPass;
        }

        // A pixel finds its shapes in the lists of its cell. What was in the page stays below them.
        void DrawSeamlessPass(in LayerPass pass, Framebuffer target, RgbaFloat? color)
        {
            BeginPass(pass, target, color);
            var instances = _frame.GetInstances(pass, _frame.Instances.AsSpan());
            if (instances.IsEmpty)
            {
                return;
            }
            var pipeline = GetSeamlessPipeline(pass);
            BindableResource buffer = Write(instances);
            entries ??= Write(_frame.Lists.Entries.AsSpan());
            cells ??= Write(_frame.Lists.Cells.AsSpan());
            for (var i = 0; i < pass.BatchCount; i++)
            {
                var (first, end) = _frame.CellsOfBatches[pass.FirstCells + i];
                if (first == end)
                {
                    continue;
                }
                commands.SetPipeline(pipeline.Others);
                commands.SetGraphicsResources(0, buffer, draws, clips, shapes, _edges.Buffer, _atlas?.Texture ?? _noAtlas, paints, stops, entries.Value, cells.Value);
                _imageArray.Set(commands, 1, _frame.Images, _frame.Images.Batches[pass.FirstBatch + i]);
                commands.PushConstant(ShaderStages.Vertex, new GpuConstants(2f / target.Width, 2f / target.Height, 0, 0));
                commands.Draw(4, (uint)(end - first), 0, (uint)first);
                DrawCalls++;
            }
        }

        void DrawPass(LayerPass pass, Framebuffer target, float depthScale, bool hasSubpixels, RgbaFloat? color)
        {
            var pipelines = GetPipelinesOfPass(pass, target, hasSubpixels);
            PipelineSet<Pipelines>? areas = null;
            Pipelines? rare = null, inClips = null, effects = null;
            var areaOfPass = BeginPass(pass, target, color);
            var scissor = new Rect32(0, 0, (int)target.Width, (int)target.Height);
            DrawInstances(_frame.GetInstances(pass, _frame.Solids.AsSpan()), isSolid: true);
            DrawInstances(_frame.GetInstances(pass, _frame.Instances.AsSpan()), isSolid: false);

            void DrawInstances(ReadOnlySpan<GpuInstance> instances, bool isSolid)
            {
                if (instances.IsEmpty)
                {
                    return;
                }
                Pipeline? lastPipeline = null;
                BindableResource buffer = Write(instances);

                // There is one batch, unless there are more images than a draw call can have. Opaque ones are drawn from the last to the first.
                var batches = _frame.Images.Batches.Slice(pass.FirstBatch, pass.BatchCount);
                var uses = isSolid ? default : _frame.Layers.GetUses(pass);
                var minPixelsBetweenEffects = GetMinPixelsBetweenEffects(uses);
                for (var i = 0; i < batches.Length; i++)
                {
                    ref readonly var batch = ref batches[isSolid ? batches.Length - 1 - i : i];
                    var (first, end) = ImageBatches.GetInstances(batch, instances);
                    while (!uses.IsEmpty)
                    {
                        ref readonly var use = ref uses[0];
                        var firstOfUse = Math.Max(ImageBatches.Find(use.FirstDraw, instances), first);
                        if (firstOfUse >= end)
                        {
                            break;
                        }

                        // Uses that follow each other with the same mode are drawn together. The shader for effects can draw everything, so small shapes between
                        // two effects go with them.
                        var (endOfUse, count) = (ImageBatches.Find(use.EndDraw, instances), 1);
                        while (endOfUse < end && count < uses.Length && use.CanShareDraw(uses[count]))
                        {
                            var next = ImageBatches.Find(uses[count].FirstDraw, instances);
                            var isJoined = next == endOfUse
                                || (use.Way == BlendWay.Effect && !use.IsLeftOut && next < end && InstanceRuns.HasFewPixels(instances[endOfUse..next], minPixelsBetweenEffects));
                            if (!isJoined)
                            {
                                break;
                            }
                            endOfUse = ImageBatches.Find(uses[count++].EndDraw, instances);
                        }
                        DrawShapes(batch, instances, first, firstOfUse);
                        first = Math.Min(endOfUse, end);
                        if (!use.IsLeftOut && firstOfUse < first)
                        {
                            DrawUses(batch, uses[..count], instances, firstOfUse, first);
                        }
                        if (endOfUse > end)
                        {
                            uses = uses[(count - 1)..];
                            break; // The rest is in the next batch
                        }
                        uses = uses[count..];
                    }
                    DrawShapes(batch, instances, first, end);
                }

                // The rare ones have the pipeline that knows all paints.
                void DrawShapes(in ImageBatch batch, ReadOnlySpan<GpuInstance> instances, int first, int end)
                {
                    if (_frame.RareDraws.IsEmpty)
                    {
                        DrawCommonShapes(batch, instances, first, end);
                        return;
                    }
                    var runs = _frame.GetRuns(instances, first, end, MinCommonPixels ?? InstanceRuns.GetMinCommonPixels(_frame.RareDraws.Length));
                    for (var i = 0; i < runs.Length; i++)
                    {
                        var run = runs[isSolid ? runs.Length - 1 - i : i]; // As the instances: the last opaque ones first
                        if (run.IsSeparate)
                        {
                            DrawWith(rare ??= GetPipelinesOfRareShapes(pass, target, hasSubpixels), batch, run.First, run.End);
                        }
                        else
                        {
                            DrawCommonShapes(batch, instances, run.First, run.End);
                        }
                    }
                }

                // The ones in clips with a shape have the pipeline that knows these, and the others the one of the pass.
                void DrawCommonShapes(in ImageBatch batch, ReadOnlySpan<GpuInstance> instances, int first, int end)
                {
                    if (_frame.ClipDraws.IsEmpty)
                    {
                        DrawWith(pipelines, batch, first, end);
                        return;
                    }
                    var runs = _frame.GetRunsOfClips(instances, first, end);
                    for (var i = 0; i < runs.Length; i++)
                    {
                        var run = runs[isSolid ? runs.Length - 1 - i : i];
                        DrawWith(run.IsSeparate ? inClips ??= GetPipelinesOfClips(pass, target, hasSubpixels) : pipelines, batch, run.First, run.End);
                    }
                }

                void DrawWith(Pipelines pipelines, in ImageBatch batch, int first, int end)
                {
                    if (first < end)
                    {
                        SetPipeline(isSolid ? pipelines.Solid! : pipelines.Others, pipelines.HasImages, batch);
                        DrawRange(first, end);
                    }
                }

                void DrawUses(in ImageBatch batch, ReadOnlySpan<BlendUse> uses, ReadOnlySpan<GpuInstance> instances, int first, int end)
                {
                    ref readonly var use = ref uses[0];
                    if (use.Way == BlendWay.Area)
                    {
                        // No frame waits for the pipeline of an area, because the one for shapes draws the same.
                        areas ??= GetPipelines(pass, target, hasSubpixels).Areas;
                        var color = _frame.Draws[use.FirstDraw].Color;
                        var content = (int)GetContentOfArea(color);
                        if ((WaitsForAreas ? GetItem(areas, content) : HasExactPipelines ? null : areas.TryGet(content)) is not { } area)
                        {
                            if (content is (int)AreaContent.Shadow or (int)AreaContent.InnerShadow)
                            {
                                effects ??= GetPipelineOfEffects(pass, target, hasSubpixels);
                                DrawWith(effects, batch, first, end);
                            }
                            else
                            {
                                DrawShapes(batch, instances, first, end);
                            }
                            return;
                        }
                        SetPipeline(area.Others, area.HasImages, batch);
                        commands.PushConstant(ShaderStages.Vertex | ShaderStages.Fragment, new GpuAreaConstants(GetConstants(first, end), color));
                        DrawRectangles(first, end, areaOfPass);
                        return;
                    }
                    if (use.Way == BlendWay.Effect)
                    {
                        effects ??= GetPipelineOfEffects(pass, target, hasSubpixels);
                        DrawWith(effects, batch, first, end);
                        return;
                    }
                    SetPipeline(GetBlendPipeline(use, target.OutputDescription, keepsAlpha && pass.Page is null, GetMixing(pass).BlendSpace.IsDisplayP3()), hasImages: true, batch);
                    if (use.Way == BlendWay.Copy)
                    {
                        commands.SetGraphicsResources(2, _layerTargets.GetCopy(target.ColorTargets[0].Target.Format) ?? _noAtlas);
                    }
                    if (use.Way is BlendWay.FilterProgram or BlendWay.FilterNeighbors)
                    {
                        commands.SetGraphicsResources(2, use.Second?.Target?.Texture ?? _noAtlas);
                    }
                    if (use.Way is BlendWay.SecondColor or BlendWay.Copy)
                    {
                        commands.PushConstant(ShaderStages.Fragment, new GpuBlendConstants((int)use.Mode, color is null ? 0 : 1), (uint)Unsafe.SizeOf<GpuConstants>());
                    }
                    if (use.Way == BlendWay.Copy)
                    {
                        // The shader also writes the pixels of a tile that the shape does not cover, and only these have a copy.
                        foreach (ref readonly var part in uses)
                        {
                            DrawPart(Math.Max(ImageBatches.Find(part.FirstDraw, instances), first), Math.Min(ImageBatches.Find(part.EndDraw, instances), end), areaOfPass.Intersect(part.Pixels));
                        }
                        return;
                    }
                    DrawRange(first, end);
                    if (use.Mode == BlendMode.Plus)
                    {
                        SetPipeline(GetLimitPipeline(target.OutputDescription), hasImages: false, batch);
                        commands.PushConstant(ShaderStages.Fragment, GetMixing(pass).IsClipped ? 1f : float.PositiveInfinity, (uint)Unsafe.SizeOf<GpuConstants>());
                        DrawRange(first, end);
                    }
                }

                void SetPipeline(Pipeline value, bool hasImages, in ImageBatch batch)
                {
                    if (value != lastPipeline)
                    {
                        lastPipeline = value;
                        PipelineChanges++;
                        commands.SetPipeline(value);
                        commands.SetGraphicsResources(0, buffer, draws, clips, shapes, _edges.Buffer, _atlas?.Texture ?? _noAtlas, paints, stops);
                    }
                    if (hasImages)
                    {
                        _imageArray.Set(commands, 1, _frame.Images, batch);
                    }
                }

                void DrawRange(int first, int end) => DrawPart(first, end, areaOfPass);

                void DrawPart(int first, int end, in PixelArea pixels)
                {
                    commands.PushConstant(ShaderStages.Vertex, GetConstants(first, end));
                    DrawRectangles(first, end, pixels);
                }

                // All instances once for each rectangle. The scissor cuts them there.
                void DrawRectangles(int first, int end, in PixelArea pixels)
                {
                    for (var i = 0; i < pixels.Count; i++)
                    {
                        if (pixels[i] != scissor)
                        {
                            scissor = pixels[i];
                            SetScissor(commands, scissor);
                        }
                        commands.Draw(4, (uint)(end - first), 0, (uint)first);
                    }
                    DrawCalls += pixels.Count;
                }

                GpuConstants GetConstants(int first, int end) => new(2f / target.Width, 2f / target.Height, depthScale, first + end - 1);
            }
        }

        // A buffer cannot be empty.
        TransientBufferRange Write<T>(ReadOnlySpan<T> values) where T : unmanaged => commands.WriteTransient(values.IsEmpty ? [default] : values);
    }

    // A GPU that draws in tiles then only loads and stores the pixels around a small area. For a large one, the whole target was faster on an Apple
    // M4 Pro: half of it took up to 16 % longer this way, and two small rectangles in opposite corners up to 37 %.
    internal static void SetRenderArea(CommandBuffer commands, Framebuffer framebuffer, in PixelArea area)
    {
        var pixels = area[0];
        for (var i = 1; i < area.Count; i++)
        {
            pixels = Rect32.Union(pixels, area[i]);
        }
        if (4L * pixels.Width * pixels.Height <= (long)framebuffer.Width * framebuffer.Height)
        {
            commands.SetRenderArea((uint)pixels.Left, (uint)pixels.Top, (uint)pixels.Width, (uint)pixels.Height);
        }
    }

    // In the shaders, -1 is the top. On a device with GraphicsDeviceOptions.PreferStandardClipSpaceYDirection it is the bottom of a viewport, so there the
    // viewport is upside down.
    private void SetViewport(CommandBuffer commands, Framebuffer framebuffer)
    {
        commands.SetFullViewports();
        if (!_device.IsClipSpaceYInverted)
        {
            commands.SetViewport(0, new(0, framebuffer.Height, framebuffer.Width, -(float)framebuffer.Height, 0, 1));
        }
    }

    private static void SetScissor(CommandBuffer commands, Rect32 pixels)
        => commands.SetScissorRect(0, (uint)pixels.Left, (uint)pixels.Top, (uint)pixels.Width, (uint)pixels.Height);

    // Blends an area of a finished picture over what is in its target, or over a background that replaces it.
    private void Convert(CommandBuffer commands, Texture source, Framebuffer framebuffer, PixelArea area, ColorConversion conversion, Vector4? background)
    {
        var pipeline = GetConvertPipelines(framebuffer.OutputDescription, background is not null).GetExact(0);
        var constants = new GpuConvertConstants(background ?? default, conversion, background is null ? 0 : 1);
        DrawLastPass(commands, source, framebuffer, area, pipeline, constants, background is not null);
    }

    private void DrawLastPass<TConstants>(CommandBuffer commands, Texture source, Framebuffer framebuffer, PixelArea area, Pipeline pipeline, in TConstants constants, bool hasBackground)
        where TConstants : unmanaged
    {
        commands.SetFramebuffer(framebuffer);
        SetRenderArea(commands, framebuffer, area);
        if (hasBackground && area[0] == new Rect32(0, 0, (int)framebuffer.Width, (int)framebuffer.Height))
        {
            commands.ClearColorTarget(0, default); // Every pixel is written, so the GPU need not load the old ones
        }
        SetViewport(commands, framebuffer);
        commands.SetPipeline(pipeline);
        commands.PushConstant(ShaderStages.Fragment, constants);
        commands.SetGraphicsResources(0, source);
        for (var i = 0; i < area.Count; i++)
        {
            SetScissor(commands, area[i]);
            commands.Draw(4, 1, 0, 0);
        }
        DrawCalls += area.Count;
    }

    private OutputPass GetOutputPass() => _outputPass ??= new(_device, _convertShaders[0], _convertLayout);

    private PipelineSet<Pipeline> GetConvertPipelines(OutputDescription output, bool hasBackground)
    {
        if (!_convertPipelines.TryGetValue((output, hasBackground), out var pipelines))
        {
            pipelines = CreateSet(output, hasBackground);
            _convertPipelines.Add((output, hasBackground), pipelines);
        }
        return pipelines;

        PipelineSet<Pipeline> CreateSet(OutputDescription output, bool hasBackground) => new(_ =>
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this); // Dispose waits for other threads
            return _device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
                hasBackground ? BlendStateDescription.SingleOverrideBlend : BlendStateDescription.SinglePremultipliedAlphaBlend, DepthStencilStateDescription.Disabled,
                RasterizerStateDescription.CullNone with { ScissorTestEnabled = true }, PrimitiveTopology.TriangleStrip,
                new ShaderSetDescription([], _convertShaders, [TargetPlan.GetBlendBits(output, !hasBackground)]), _convertLayout, output)
            {
                PushConstantRanges = [new(ShaderStages.Fragment, 0, (uint)Unsafe.SizeOf<GpuConvertConstants>())],
            });
        }, 1);
    }

    // Those for what the common shapes of the pass have, or others that can draw more until these are ready.
    private Pipelines GetPipelinesOfPass(in LayerPass pass, Framebuffer target, bool hasSubpixels)
        => GetItem(GetPipelines(pass, target, hasSubpixels).Shapes, Math.Max((int)GetContent(pass), MinContent));

    private Pipelines GetPipelinesOfClips(in LayerPass pass, Framebuffer target, bool hasSubpixels)
        => GetItem(GetPipelines(pass, target, hasSubpixels).Shapes, Math.Max((int)FrameContent.Clips, MinContent));

    private Pipelines GetPipelinesOfRareShapes(in LayerPass pass, Framebuffer target, bool hasSubpixels)
        => GetItem(GetPipelines(pass, target, hasSubpixels).Shapes, Math.Max((int)FrameContent.AllPaints, MinContent));

    // What a large area has, from the color of its draw.
    private AreaContent GetContentOfArea(Vector4 color)
    {
        ref readonly var paint = ref _frame.Paints.Paints[(int)color.X];
        // A two-circle gradient needs the rare gradient math, but none of the image samplers.
        var kind = (GpuPaintKind)(paint.Flags & 0xFF);
        if (kind == GpuPaintKind.RadialStops)
        {
            return AreaContent.Radial;
        }
        return GpuPaint.IsRare(paint.Flags) ? AreaContent.AllPaints : kind switch
        {
            GpuPaintKind.LinearStops => paint.End.X == 1 ? AreaContent.OnePiece : AreaContent.Linear,
            GpuPaintKind.CircleStops => AreaContent.Circle,
            GpuPaintKind.SweepStops => AreaContent.Sweep,
            GpuPaintKind.Shadow => AreaContent.Shadow,
            GpuPaintKind.InnerShadow => AreaContent.InnerShadow,
            GpuPaintKind.Image => (GpuImageFilter)(paint.Flags >> 20 & 0xF) == GpuImageFilter.Nearest ? AreaContent.Nearest : AreaContent.Image,
            GpuPaintKind.Layer => AreaContent.Layer,
            _ => AreaContent.AllPaints,
        };
    }

    // The one for shadows and layers with a filter. It can draw everything, so it is there after the first frames.
    private Pipelines GetPipelineOfEffects(in LayerPass pass, Framebuffer target, bool hasSubpixels) => GetPipelines(pass, target, hasSubpixels).Shapes.Get((int)FrameContent.Effects);

    // The one for the shapes of a seamless layer. All pages have the same format. Its shader draws the effects too.
    private Pipelines GetSeamlessPipeline(in LayerPass pass)
    {
        if (pass.IsPlaneSeamless)
        {
            return _seamlessPlanePipelines.GetExact(GetMixing(pass).BlendSpace.IsDisplayP3() ? 1 : 0);
        }
        // A pixel looks at all shapes at once. The shader always knows clips with a shape.
        var content = (int)(_frame.HasRareDraws(pass) ? FrameContent.AllPaints : _frame.HasClipDraws(pass) || _frame.HasCommonClips ? FrameContent.Images : GetContent(pass));
        foreach (ref readonly var use in _frame.Layers.GetUses(pass))
        {
            content = use.Way == BlendWay.Effect ? (int)FrameContent.Effects : content;
        }
        var mixing = GetMixing(pass);
        return GetItem(GetSeamlessPipelines(mixing.BlendSpace, mixing.IsClipped), Math.Max(content, MinContent));
    }

    // The same limits as for rare shapes, because a change of the pipeline takes as long.
    private long GetMinPixelsBetweenEffects(ReadOnlySpan<BlendUse> uses)
    {
        if (MinCommonPixels is { } pixels)
        {
            return pixels;
        }
        var count = 0;
        foreach (ref readonly var use in uses)
        {
            count += use.Way == BlendWay.Effect ? 1 : 0;
        }
        return InstanceRuns.GetMinCommonPixels(count);
    }

    private Pipelines GetItem(PipelineSet<Pipelines> pipelines, int content) => HasExactPipelines ? pipelines.GetExact(content) : pipelines.Get(content);

    private Pipelines CreateSeamlessPlanePipeline(bool isDisplayP3)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        return new(null, _device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
            BlendStateDescription.SinglePremultipliedAlphaBlend, DepthStencilStateDescription.Disabled, RasterizerStateDescription.CullNone, PrimitiveTopology.TriangleStrip,
            isDisplayP3 ? new ShaderSetDescription([], _seamlessPlaneShaders, [new(0, true)]) : new ShaderSetDescription([], _seamlessPlaneShaders),
            [_seamlessLayout, _imageArray.Layout], LayerTargets.OutputWithoutDepth)
        {
            PushConstantRanges = [new(ShaderStages.Vertex, 0, (uint)Unsafe.SizeOf<GpuConstants>())],
        }), HasImages: true);
    }

    private PipelineSet<Pipelines> GetSeamlessPipelines(BlendSpace blendSpace, bool isClipped)
        => _seamlessPipelines[(int)blendSpace * 2 + (isClipped ? 0 : 1)] ??= CreateSeamlessPipelines(LayerTargets.OutputWithoutDepth, blendSpace, isClipped);

    private PipelineSet<Pipelines> CreateSeamlessPipelines(OutputDescription output, BlendSpace blendSpace, bool isClipped)
    {
        return new(content => Create((FrameContent)content), (int)FrameContent.Effects + 1);

        Pipelines Create(FrameContent content)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this); // Dispose waits for the other thread
            return new(null, _device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
                BlendStateDescription.SinglePremultipliedAlphaBlend, DepthStencilStateDescription.Disabled, RasterizerStateDescription.CullNone, PrimitiveTopology.TriangleStrip,
                new ShaderSetDescription([], _seamlessShaders, GetConstants(content, blendSpace, isClipped, output)), [_seamlessLayout, _imageArray.Layout], output)
            {
                PushConstantRanges = [new(ShaderStages.Vertex, 0, (uint)Unsafe.SizeOf<GpuConstants>())],
            }), HasImages: true);
        }
    }

    // What the common shapes of the pass need. The rare ones and the effects have pipelines of their own.
    private FrameContent GetContent(in LayerPass pass) => _frame.HasCommonClips ? FrameContent.Clips
        : _frame.HasCommonImages && _frame.Images.Batches[pass.FirstBatch].PageCount > 0 ? FrameContent.Images
        : _frame.HasCommonGradients ? FrameContent.Gradients
        : FrameContent.Colors;

    private (PipelineSet<Pipelines> Shapes, PipelineSet<Pipelines> Areas) GetPipelines(in LayerPass pass, Framebuffer target, bool hasSubpixels)
    {
        var mixing = GetMixing(pass);
        return GetPipelines(target.OutputDescription, hasSubpixels, mixing.BlendSpace, mixing.IsClipped);
    }

    // A layer can mix in another way than the frame.
    private ColorMixing GetMixing(in LayerPass pass) => pass.Page is { } page ? page.Mixing : _frame.Mixing;

    private (PipelineSet<Pipelines> Shapes, PipelineSet<Pipelines> Areas) GetPipelines(OutputDescription output, bool hasSubpixels, BlendSpace blendSpace, bool isClipped)
    {
        var key = (output, hasSubpixels, blendSpace, isClipped);
        if (!_pipelines.TryGetValue(key, out var pipelines))
        {
            pipelines = CreatePipelines(output, hasSubpixels, blendSpace, isClipped);
            _pipelines.Add(key, pipelines);
        }
        return pipelines;
    }

    private (PipelineSet<Pipelines> Shapes, PipelineSet<Pipelines> Areas) CreatePipelines(OutputDescription output, bool hasSubpixels, BlendSpace blendSpace, bool isClipped)
    {
        // What comes later has a larger depth. A shape does not blend its edges over its own inside.
        var hasDepth = output.DepthAttachment is not null;
        var test = hasDepth ? new DepthStencilStateDescription(true, false, ComparisonKind.Greater) : DepthStencilStateDescription.Disabled;
        var write = new DepthStencilStateDescription(true, true, ComparisonKind.Greater);
        var blend = BlendStateDescription.SinglePremultipliedAlphaBlend;
        return (new(content => Create((FrameContent)content), (int)FrameContent.Effects + 1), new(content => CreateArea((AreaContent)content), (int)AreaContent.AllPaints + 1, isChain: false));

        Pipelines Create(FrameContent content)
        {
            var hasImages = content >= FrameContent.Images;
            var solid = hasDepth ? CreatePipeline(BlendStateDescription.SingleOverrideBlend, write, GetSolidShaders(hasImages), GetConstants(content, blendSpace, isClipped, output, blends: false), hasImages) : null;
            try
            {
                var (shaders, shadersWithImages) = hasSubpixels ? (_subpixelShaders, _subpixelShadersWithImages) : (_shapeShaders, _shapeShadersWithImages);
                ObjectDisposedException.ThrowIf(_isDisposed, this); // Dispose waits for the other thread
                return new(solid, CreatePipeline(hasSubpixels ? s_subpixelBlend : blend, test, hasImages ? shadersWithImages : shaders, GetConstants(content, blendSpace, isClipped, output), hasImages), hasImages);
            }
            catch
            {
                solid?.Dispose();
                throw;
            }
        }

        Pipelines CreateArea(AreaContent content)
        {
            var hasImages = content >= AreaContent.Image;
            var kind = content switch
            {
                AreaContent.OnePiece or AreaContent.Linear => GpuPaintKind.LinearStops,
                AreaContent.Circle => GpuPaintKind.CircleStops,
                AreaContent.Radial => GpuPaintKind.RadialStops,
                AreaContent.Sweep => GpuPaintKind.SweepStops,
                AreaContent.Shadow => GpuPaintKind.Shadow,
                AreaContent.InnerShadow => GpuPaintKind.InnerShadow,
                AreaContent.Image or AreaContent.Nearest => GpuPaintKind.Image,
                AreaContent.Layer => GpuPaintKind.Layer,
                _ => default,
            };
            var baseContent = content switch
            {
                AreaContent.Radial or AreaContent.AllPaints => FrameContent.AllPaints,
                AreaContent.Shadow or AreaContent.InnerShadow => FrameContent.Gradients,
                _ => FrameContent.Images,
            };
            var hasEffects = content is AreaContent.Shadow or AreaContent.InnerShadow or AreaContent.AllPaints;
            SpecializationConstant[] constants =
            [
                .. GetConstants(baseContent, blendSpace, isClipped, output, hasEffects: hasEffects),
                new(3, content == AreaContent.OnePiece), new(6, (uint)kind), new(9, content == AreaContent.Nearest),
            ];
            return new(null, CreatePipeline(blend, test, hasImages ? _areaShadersWithImages : _areaShaders, constants, hasImages, isArea: true), hasImages);
        }

        Shader[] GetSolidShaders(bool hasImages) => hasImages ? _solidShadersWithImages : _solidShaders;

        Pipeline CreatePipeline(BlendStateDescription blend, DepthStencilStateDescription depth, Shader[] shaders, SpecializationConstant[] constants, bool hasImages, bool isArea = false) => _device.CreateGraphicsPipeline(new GraphicsPipelineDescription(
            blend, depth, RasterizerStateDescription.CullNone with { ScissorTestEnabled = true }, PrimitiveTopology.TriangleStrip, new ShaderSetDescription([], shaders, constants), hasImages ? [_layout, _imageArray.Layout] : [_layout], output)
        {
            PushConstantRanges = isArea ? [new(ShaderStages.Vertex | ShaderStages.Fragment, 0, (uint)Unsafe.SizeOf<GpuAreaConstants>())] : [new(ShaderStages.Vertex, 0, (uint)Unsafe.SizeOf<GpuConstants>())],
        });
    }

    private SpecializationConstant[] GetConstants(FrameContent content, BlendSpace blendSpace, bool isClipped, OutputDescription output, bool blends = true, bool hasEffects = false) =>
    [
        new(0, content >= FrameContent.Gradients), new(1, content >= FrameContent.AllPaints), new(2, hasEffects || content >= FrameContent.Effects),
        new(4, content >= FrameContent.AllPaints),
        new(5, blendSpace switch { BlendSpace.Linear => isClipped ? 0u : 3u, BlendSpace.EncodedSrgb => isClipped ? 1u : 4u, _ => isClipped ? 5u : 6u }),
        new(7, content >= FrameContent.Clips), TargetPlan.GetBlendBits(output, blends), new(10, FiltersInShader),
    ];

    // What the shapes have. Each one has pipelines of its own, which can also draw what is before it, but not as fast: with gradients in its shader, a pixel
    // of a color takes 8 % longer, and with images, one of a gradient takes 6 % longer. With clips, a whole frame of small shapes took up to 13 % longer.
    // With all paints, a pixel of a gradient takes 10 % longer, and one of an image 40 %. Only the rare shapes and the effects themselves have the last ones.
    private enum FrameContent
    {
        Colors,
        Gradients,
        Images,
        Clips, // With a shape, and all of the above in them
        AllPaints, // Also the rare ones, and clips that have tiles
        Effects,
    }

    // What a large area has. Only the last one can draw everything.
    private enum AreaContent
    {
        OnePiece, // A linear gradient without a search for its piece
        Linear,
        Circle,
        Radial,
        Sweep,
        Shadow,
        InnerShadow,
        Image,
        Nearest,
        Layer,
        AllPaints, // Also the rare ones
    }

    // Where a frame is drawn: into the framebuffer, or first into a target of the renderer. Both can have more pixels than the view. The last one is what
    // the caller of the renderer has, also for a picture that is drawn before the frame.
    private readonly record struct FrameTarget(
        Framebuffer Framebuffer,
        WorkingTarget? WorkingTarget,
        Rect32 View,
        TargetPlan Plan,
        FrameExtent Extent,
        Framebuffer TargetOfCaller,
        int PlaneTargetId = 0,
        long MaxLayerPixels = -1,
        bool HasSharpEdges = false,
        bool IsPartOfFrame = false);

    // Those of the shapes: what is opaque and has a depth, and the others. Or the one of large areas.
    private sealed record Pipelines(Pipeline? Solid, Pipeline Others, bool HasImages) : IDisposable
    {
        public void Dispose()
        {
            Solid?.Dispose();
            Others.Dispose();
        }
    }
}
