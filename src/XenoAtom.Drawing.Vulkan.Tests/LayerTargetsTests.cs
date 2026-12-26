using System.Numerics;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Vulkan.Tests;

/// <summary>Tests the sizes of the textures of layers. They need no device.</summary>
[TestClass]
public sealed class LayerTargetsTests
{
    [TestMethod]
    public void ExactLength_IsTheNextSumOfTwoPowersOfTwo()
    {
        var next = 0u;
        for (var length = 1u << 14; length > 0; length--)
        {
            next = BitOperations.PopCount(length) <= 2 ? length : next;
            Assert.AreEqual(next, LayerTargets.GetExactLength(length), $"{length}");
        }
    }

    [TestMethod]
    public void PlacesInAnExactLength_StayTheSameAfterADivision()
    {
        // Filter.glsl reads at multiples of 1/1024 of a pixel.
        var random = new RandomNumbers(1);
        for (var length = 1u; length <= 1 << 13; length = LayerTargets.GetExactLength(length + 1))
        {
            Assert.AreEqual(0, CountErrors(length), $"{length}");
        }
        Assert.IsGreaterThan(100, CountErrors(112));
        Assert.IsGreaterThan(100, CountErrors(1080));

        int CountErrors(uint length)
        {
            var count = 0;
            for (var i = 0; i < 20_000; i++)
            {
                var place = random.NextInt((int)length * 1024) / 1024f;
                var share = place / length;
                count += share * length == place ? 0 : 1;
            }
            return count;
        }
    }
}
