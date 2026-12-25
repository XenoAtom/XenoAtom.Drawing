using XenoAtom.Drawing.Benchmarks.Scenes;

namespace XenoAtom.Drawing.Benchmarks.Rendering;

/// <summary>A library that draws the frames of a scene into a texture.</summary>
internal abstract class SceneRenderer : IDisposable
{
    public abstract string Name { get; }

    /// <summary>Gets what a scene is loaded with and draws to.</summary>
    public abstract SceneCanvas Canvas { get; }

    /// <summary>Records a frame that a scene draws, and submits it.</summary>
    public abstract void Submit(Scene scene, SceneFrame frame);

    /// <summary>Records a frame with a picture, and submits it.</summary>
    public abstract void Submit(object picture, in Matrix3x2F64 matrix);

    /// <summary>Waits until the GPU is done.</summary>
    public abstract void Wait();

    /// <summary>Draws a picture, and gets how long the GPU worked on it, in milliseconds.</summary>
    public abstract double MeasureGpuTime(object picture);

    /// <summary>Writes what was drawn last.</summary>
    public abstract void Save(string file);

    public abstract void Dispose();
}
