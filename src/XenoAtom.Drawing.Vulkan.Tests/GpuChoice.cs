using System.Globalization;
using XenoAtom.Graphics;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Chooses the GPU for the tests and for the benchmarks, on a computer with several ones.</summary>
internal static class GpuChoice
{
    /// <summary>The environment variable with the number of a GPU or a part of its name. The benchmarks list the numbers.</summary>
    public const string Variable = "XENOATOM_DRAWING_GPU";

    /// <summary>Gets whether the variable names a GPU, so that there must be one.</summary>
    public static bool IsSet => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Variable));

    /// <summary>Gets the GPU that the variable names, or the best one without it.</summary>
    /// <exception cref="InvalidOperationException">There is no such GPU, or it is too old.</exception>
    public static GraphicsAdapter GetAdapter(GraphicsManager manager)
        => IsSet ? manager.Adapters[Find(manager, Environment.GetEnvironmentVariable(Variable)!)] : manager.GetBestAdapter();

    /// <summary>Gets the number of a GPU.</summary>
    /// <param name="manager">What knows all GPUs.</param>
    /// <param name="name">A number, or a part of a name.</param>
    /// <exception cref="InvalidOperationException">There is no such GPU, or it is too old.</exception>
    public static int Find(GraphicsManager manager, string name)
    {
        var adapters = manager.Adapters.ToArray();
        if (!int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index >= adapters.Length) // 4070 is a part of a name
        {
            index = 0;
            while (index < adapters.Length && !(adapters[index].IsSupported && adapters[index].DeviceName.Contains(name, StringComparison.OrdinalIgnoreCase)))
            {
                index++;
            }
        }
        return index < adapters.Length && adapters[index].IsSupported
            ? index
            : throw new InvalidOperationException($"No GPU with Vulkan 1.3 is called '{name}'. This computer has {string.Join("; ", adapters.Select((adapter, i) => $"{i.ToString(CultureInfo.InvariantCulture)}: {adapter.DeviceName}"))}.");
    }
}
