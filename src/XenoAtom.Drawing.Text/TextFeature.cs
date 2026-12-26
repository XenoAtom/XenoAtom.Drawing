// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing.Text;

/// <summary>A feature of a font for a part of a text only, such as other digits in one word.</summary>
/// <param name="Feature">The feature. It wins over the same one in <see cref="FontOptions.Features"/>.</param>
/// <param name="Range">The part, with places in the paragraph. What is outside of the shaped text has no effect.</param>
public readonly record struct TextFeature(FontFeature Feature, TextRange Range);
