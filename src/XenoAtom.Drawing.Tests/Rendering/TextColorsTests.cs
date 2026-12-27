// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;

namespace XenoAtom.Drawing.Tests.Rendering;

[TestClass]
public class TextColorsTests
{
    // A program text has about a dozen colors. If too many of them had the same tables, they would push each other out in each row of cells.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TheColorsOfAProgramText_KeepTheirTables(bool hasSubpixels)
    {
        var target = new CellTarget(new BitmapSpan(new byte[4], new(1, 1), 4, BitmapFormat.Rgba8Srgb, BitmapAlpha.Opaque), new(0, 0, 1, 1), BlendSpace.Linear, null);
        var random = new Random(12);
        for (var i = 0; i < 1000; i++)
        {
            var (colors, ground, texts) = (new TextColors(), GetColor(random), new Vector4[12]);
            colors.Begin(target, 1);
            foreach (ref var text in texts.AsSpan())
            {
                text = GetColor(random);
            }
            for (var use = 0; use < 6; use++)
            {
                foreach (var text in texts)
                {
                    Assert.AreEqual(use >= 3, colors.TryGet(target, ground, text, hasSubpixels, out var pixels), $"Colors {i}, use {use}");
                    Assert.AreEqual(use >= 3 ? 256 : 0, pixels.Length);
                }
            }
        }

        static Vector4 GetColor(Random random)
            => Color.FromSrgb((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)).ToPremultiplied();
    }
}
