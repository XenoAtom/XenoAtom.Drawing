#pragma warning disable CS0649 // Nothing sets them
using XenoAtom.Drawing.Metal;
using static Pomme.Metal;
using static Pomme.QuartzCore;

namespace XenoAtom.Drawing.Docs.Tests;

/// <summary>What the code for Metal takes from the program around it: the names of <see cref="Surroundings"/>, with the types of Metal.</summary>
public abstract class MetalSurroundings : Surroundings
{
    protected new MTLDeviceProtocol device;
    protected new MetalRenderer renderer = null!;
    protected new MTLCommandBufferProtocol commands;
    protected new MTLTextureProtocol target;
    protected new MTLTextureProtocol sceneTexture;
    protected MTLCommandQueueProtocol queue;
    protected CAMetalLayer layer;

    protected abstract void DrawScene(MTLCommandBufferProtocol commands, MTLTextureProtocol target);
}
