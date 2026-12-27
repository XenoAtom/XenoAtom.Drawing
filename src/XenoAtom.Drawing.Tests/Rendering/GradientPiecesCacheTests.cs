using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using XenoAtom.Drawing.Testing;

namespace XenoAtom.Drawing.Tests.Rendering;

using Colors = XenoAtom.Drawing.Colors; // Other tests have a namespace with this name

/// <summary>Tests which gradients share their pieces, and when the cache frees them.</summary>
[TestClass]
public sealed class GradientPiecesCacheTests
{
    [TestMethod]
    public void NewGradientsWithTheSameColors_ShareTheirPieces()
    {
        var cache = new GradientPiecesCache();
        cache.BeginFrame();
        var first = cache.GetPieces(Create(0, ColorSpace.Oklab, 0.5, Colors.Gold), BlendSpace.Linear);
        Assert.AreSame(first, cache.GetPieces(Create(7, ColorSpace.Oklab, 0.5, Colors.Gold), BlendSpace.Linear)); // Another place
        Assert.AreSame(first, cache.GetPieces(new RadialGradient(new(5, 5), 10, Create(0, ColorSpace.Oklab, 0.5, Colors.Gold).Stops), BlendSpace.Linear)); // Another kind
        Assert.AreEqual(1, cache.Count);

        // Everything that the colors depend on
        GradientPieces[] others =
        [
            cache.GetPieces(Create(0, ColorSpace.Oklab, 0.5, Colors.Gold), BlendSpace.EncodedSrgb),
            cache.GetPieces(Create(0, ColorSpace.EncodedSrgb, 0.5, Colors.Gold), BlendSpace.Linear),
            cache.GetPieces(Create(0, ColorSpace.Oklab, 0.6, Colors.Gold), BlendSpace.Linear),
            cache.GetPieces(Create(0, ColorSpace.Oklab, 0.5, Colors.Gold.WithAlpha(0.5f)), BlendSpace.Linear),
            cache.GetPieces(Create(0, ColorSpace.Oklab, 0.5, Colors.Teal), BlendSpace.Linear),
            cache.GetPieces(new LinearGradient(new(0, 0), new(1, 0), Colors.Red, Colors.Blue), BlendSpace.Linear),
            cache.GetPieces(CreateWith(ColorSpace.Oklch, HueDirection.Shorter, false, default), BlendSpace.Linear),
            cache.GetPieces(CreateWith(ColorSpace.Oklch, HueDirection.Longer, false, default), BlendSpace.Linear),
            cache.GetPieces(CreateWith(ColorSpace.Oklch, HueDirection.Shorter, true, default), BlendSpace.Linear),
            cache.GetPieces(CreateWith(ColorSpace.Oklch, HueDirection.Shorter, false, new(0, Colors.Red) { MiddleOffset = 0.2 }), BlendSpace.Linear),
            cache.GetPieces(CreateWith(ColorSpace.Oklch, HueDirection.Shorter, false, new(0, ColorComponents.From(Colors.Red, ColorSpace.Oklch))), BlendSpace.Linear),
        ];
        Assert.AreEqual(others.Length + 1, others.Append(first).Distinct().Count());
        Assert.AreEqual(others.Length + 1, cache.Count);

        // The pieces are the ones that a gradient would compute alone.
        var alone = new GradientPieces(Create(0, ColorSpace.EncodedSrgb, 0.5, Colors.Gold), BlendSpace.Linear);
        Assert.IsTrue(alone.Pieces.SequenceEqual(others[1].Pieces, EqualityComparer<GradientPiece>.Create(static (left, right)
            => left.Color0 == right.Color0 && left.Color1 == right.Color1 && left.Color2 == right.Color2 && left.Color3 == right.Color3)));

        static LinearGradient CreateWith(ColorSpace space, HueDirection direction, bool isAlphaSeparate, GradientStop first)
            => new(default, new(1, 0), [first == default ? new(0, Colors.Red) : first, new(1, Colors.Blue)]) { Interpolation = space, HueDirection = direction, IsAlphaSeparate = isAlphaSeparate };
    }

    [TestMethod]
    public void OnlyGradientsWithTheSameGamut_SharePieces()
    {
        var cache = new GradientPiecesCache();
        cache.BeginFrame();
        var all = new HashSet<GradientPieces>();
        foreach (var gamut in Enum.GetValues<ColorSpace>().Cast<ColorSpace?>().Prepend(null))
        {
            foreach (var blendSpace in Enum.GetValues<BlendSpace>())
            {
                var pieces = cache.GetPieces(CreateGradient(), blendSpace);
                Assert.IsTrue(all.Add(pieces));
                Assert.AreSame(pieces, cache.GetPieces(CreateGradient(), blendSpace));
            }

            LinearGradient CreateGradient() => new(default, new(1, 0), Colors.Red, Colors.Blue) { Gamut = gamut };
        }
    }

    [TestMethod]
    public void TheUnusedBytesOfAStop_DoNotCount()
    {
        var cache = new GradientPiecesCache();
        cache.BeginFrame();
        var pieces = cache.GetPieces(Create(0, ColorSpace.Oklab, 0.5, Colors.Gold), BlendSpace.Linear);
        var other = Create(0, ColorSpace.Oklab, 0.5, Colors.Gold);
        foreach (ref var stop in other.StopArray.AsSpan())
        {
            // All bytes are written, then the fields again.
            var (offset, color) = stop;
            MemoryMarshal.AsBytes(new Span<GradientStop>(ref stop)).Fill(0xA5);
            GetOffset(ref stop) = offset;
            GetColor(ref stop) = color;
            GetComponents(ref stop) = null;
            GetMiddleOffset(ref stop) = null;
        }
        Assert.IsTrue(other.Stops.SequenceEqual(Create(0, ColorSpace.Oklab, 0.5, Colors.Gold).Stops));
        Assert.AreSame(pieces, cache.GetPieces(other, BlendSpace.Linear));

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<Offset>k__BackingField")]
        static extern ref double GetOffset(ref GradientStop stop);

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<Color>k__BackingField")]
        static extern ref Color GetColor(ref GradientStop stop);

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<Components>k__BackingField")]
        static extern ref ColorComponents? GetComponents(ref GradientStop stop);

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<MiddleOffset>k__BackingField")]
        static extern ref double? GetMiddleOffset(ref GradientStop stop);
    }

    /// <summary>0 and -0 are equal, and so are all NaN. Equal keys need the same hash.</summary>
    [TestMethod]
    public void EqualNumbersWithOtherBits_ShareTheirPieces()
    {
        var cache = new GradientPiecesCache();
        cache.BeginFrame();
        var otherNaN = BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(float.NaN) ^ 0x12345);
        foreach (var (number, other) in (ReadOnlySpan<(float, float)>)[(0f, -0f), (float.NaN, otherNaN)])
        {
            Assert.AreNotEqual(BitConverter.SingleToInt32Bits(number), BitConverter.SingleToInt32Bits(other));
            foreach (var isOffset in (ReadOnlySpan<bool>)[false, true])
            {
                var pieces = cache.GetPieces(CreateWith(number, isOffset), BlendSpace.Linear);
                Assert.AreSame(pieces, cache.GetPieces(CreateWith(other, isOffset), BlendSpace.Linear), $"{number}, offset: {isOffset}");
            }
        }

        static LinearGradient CreateWith(float number, bool isOffset)
            => Create(0, ColorSpace.Oklab, isOffset ? number : 0.5, isOffset ? Colors.Gold : Color.FromLinear(number, 0.5f, number));
    }

    [TestMethod]
    public void AGradientThatStays_DoesNotAskAgain()
    {
        var (cache, other) = (new GradientPiecesCache(), new GradientPiecesCache());
        var gradient = Create(0, ColorSpace.Oklab, 0.5, Colors.Gold);
        var pieces = cache.GetPieces(gradient, BlendSpace.Linear);
        Assert.AreSame(pieces, other.GetPieces(gradient, BlendSpace.Linear)); // Another renderer
        Assert.AreEqual((1, 0), (cache.Count, other.Count));

        // It keeps them when the entry is freed.
        BeginFrames(cache, 3 * GradientPiecesCache.MaxAge);
        Assert.AreEqual(0, cache.Count);
        Assert.AreSame(pieces, cache.GetPieces(gradient, BlendSpace.Linear));
        Assert.AreEqual(0, cache.Count);
    }

    [TestMethod]
    public void WhatEachFrameUses_Stays()
    {
        var cache = new GradientPiecesCache();
        var used = cache.GetPieces(Create(0, ColorSpace.Oklab, 0.5, Colors.Gold), BlendSpace.Linear);
        cache.GetPieces(Create(0, ColorSpace.Oklab, 0.5, Colors.Teal), BlendSpace.Linear);
        for (var i = 0; i < 3 * GradientPiecesCache.MaxAge; i++)
        {
            cache.BeginFrame();
            Assert.AreSame(used, cache.GetPieces(Create(i, ColorSpace.Oklab, 0.5, Colors.Gold), BlendSpace.Linear));
        }
        Assert.AreEqual(1, cache.Count);
    }

    [TestMethod]
    public void TheCache_HasALimit()
    {
        var cache = new GradientPiecesCache();
        var random = new RandomNumbers(1);
        for (var frame = 0; frame < 5; frame++)
        {
            cache.BeginFrame();
            var first = CreateRandom(2);
            var pieces = cache.GetPieces(first, BlendSpace.EncodedSrgb);
            for (var i = 0; i < 1500; i++)
            {
                var gradient = CreateRandom(2);
                Assert.AreSame(cache.GetPieces(gradient, BlendSpace.EncodedSrgb), gradient.GetPieces(BlendSpace.EncodedSrgb)); // Also without a place
                Assert.IsLessThanOrEqualTo(GradientPiecesCache.MaxCount, cache.Count);
            }
            Assert.AreSame(pieces, cache.GetPieces(new LinearGradient(default, new(1, 1), first.Stops), BlendSpace.EncodedSrgb)); // The colors of this frame stay
        }

        // Large ones reach the limit of the pieces before.
        cache.BeginFrame();
        for (var i = 0; i < 40; i++)
        {
            cache.GetPieces(CreateRandom(6000), BlendSpace.Linear);
        }
        Assert.IsLessThanOrEqualTo(GradientPiecesCache.MaxPieces / 5000, cache.Count);

        LinearGradient CreateRandom(int count) => new(default, new(1, 0),
            [.. Enumerable.Range(0, count).Select(i => new GradientStop(i / (count - 1.0), Color.FromLinear((float)random.Next(0, 1), (float)random.Next(0, 1), (float)random.Next(0, 1))))]);
    }

    [TestMethod]
    public void OldEntries_LeaveNothingInMemory()
    {
        var cache = new GradientPiecesCache();
        var weak = Add(cache);
        BeginFrames(cache, 3 * GradientPiecesCache.MaxAge);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.IsFalse(weak.IsAlive);
        GC.KeepAlive(cache);

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference Add(GradientPiecesCache cache) => new(cache.GetPieces(Create(0, ColorSpace.Oklab, 0.5, Colors.Gold), BlendSpace.Linear));
    }

    [TestMethod]
    public void AnimationWithTheSameColors_OnlyAllocatesItsGradients()
    {
        var cache = new GradientPiecesCache();
        var (gradients, allocated) = (new LinearGradient[1000], 0L);
        for (var frame = 0; frame < 400; frame++)
        {
            for (var i = 0; i < gradients.Length; i++)
            {
                gradients[i] = Create(i, ColorSpace.Oklab, 0.5, i % 2 == 0 ? Colors.Gold : Colors.Teal);
            }
            var before = GC.GetAllocatedBytesForCurrentThread();
            cache.BeginFrame();
            foreach (var gradient in gradients)
            {
                cache.GetPieces(gradient, BlendSpace.EncodedSrgb);
            }
            allocated += frame < 250 ? 0 : GC.GetAllocatedBytesForCurrentThread() - before; // Both dictionaries have their size by then
        }
        Assert.AreEqual(0, allocated);
    }

    private static void BeginFrames(GradientPiecesCache cache, int count)
    {
        for (var i = 0; i < count; i++)
        {
            cache.BeginFrame();
        }
    }

    private static LinearGradient Create(double start, ColorSpace interpolation, double offset, Color middle)
        => new(new(start, 0), new(start + 50, 0), [new(0, Colors.Red), new(offset, middle), new(1, Colors.Blue)]) { Interpolation = interpolation };
}
