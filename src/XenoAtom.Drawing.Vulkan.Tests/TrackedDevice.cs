using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>A device that knows what was created, and can fail.</summary>
internal sealed class TrackedDevice : IDisposable
{
    private readonly List<GraphicsObject> _objects = []; // Another thread creates pipelines
    private readonly bool _isLost;
    private int _countUntilFailure = -1;
    private int _nextSweep = 1000;

    public TrackedDevice(bool isLost = false)
    {
        _isLost = isLost;
        Device = GpuTarget.Device.Adapter.CreateDevice(new GraphicsDeviceOptions { OnResourceCreated = OnCreated });
        TakeAlive(); // It has some samplers of its own
    }

    public GraphicsDevice Device { get; }

    /// <summary>Does something while one creation fails.</summary>
    /// <returns>Whether there were so many creations. The error does not always get to the caller, because a picture can be drawn without an image.</returns>
    public bool Fail(int index, Action action)
    {
        lock (_objects)
        {
            _countUntilFailure = index;
        }
        try
        {
            action();
        }
        catch (GraphicsException ex) when (ex.Data.Contains(this))
        {
        }
        lock (_objects)
        {
            var hasFailed = _countUntilFailure < 0;
            _countUntilFailure = -1;
            return hasFailed;
        }
    }

    /// <summary>Forgets all objects, and gets the kinds of those that are not disposed.</summary>
    public string TakeAlive()
    {
        lock (_objects)
        {
            var alive = string.Join(", ", _objects.Where(static item => !item.IsDisposed).Select(static item => item.GetType().Name));
            _objects.Clear();
            return alive;
        }
    }

    /// <summary>Gets how many objects are not disposed.</summary>
    public int CountAlive()
    {
        lock (_objects)
        {
            return _objects.Count(static item => !item.IsDisposed);
        }
    }

    public void Dispose() => Device.Dispose();

    private void OnCreated(GraphicsObject item)
    {
        lock (_objects)
        {
            if (_objects.Count >= _nextSweep)
            {
                _objects.RemoveAll(static item => item.IsDisposed); // A long test creates very many
                _nextSweep = 2 * _objects.Count + 1000;
            }
            _objects.Add(item);
            if (_countUntilFailure < 0 || _countUntilFailure-- > 0)
            {
                return;
            }
        }
        GraphicsException exception = _isLost ? new GraphicsDeviceLostException() : new GraphicsException("There is no memory.");
        exception.Data.Add(this, null);
        throw exception;
    }
}
