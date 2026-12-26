// The colors of paints that are not one color. Who includes this file includes Shared.glsl first.
#include "Srgb.glsl"
#include "Shadow.glsl"

// Only for the command "shaders" of the benchmarks: its shaders define some of these names, and the ones of the renderer none.
// STUDY_SALT            a constant that makes a shader one that no driver has seen
// STUDY_LEAN_GRADIENTS  no circles with two centers, and only Pad
// STUDY_NO_PATTERN      gradients without the pattern against bands
// STUDY_PLAIN_IMAGES    images without tiles, a cubic filter, nine parts and an extended range, for a target with linear light
// STUDY_NO_LAYERS, STUDY_ONLY_LAYERS, STUDY_NO_GRADIENTS
// STUDY_UNIFORM_PAINTS  the paints in a uniform buffer, for shaders without an array of textures
#ifdef STUDY_SALT
layout(constant_id = 9) const float StudySalt = 1.2345e-30; // NewPipelineStudy changes this number in the SPIR-V. ShaderStudy sets 0
#endif

// The kind of a paint: the lowest 8 bits of its flags.
const uint PaintLinearStops = 1;
const uint PaintCircleStops = 2; // Both circles have the same center
const uint PaintRadialStops = 3;
const uint PaintSweepStops = 4;
const uint PaintShadow = 5;
const uint PaintInnerShadow = 6;

// What is outside of a gradient: the next 4 bits.
const uint SpreadPad = 0;
const uint SpreadRepeat = 1;
const uint SpreadReflect = 2;

// What the target gets: the next bits.
const uint TargetEncoded = 1; // The numbers of sRGB, and not linear light
const uint TargetClipped = 2; // Only numbers from 0 to 1
const uint TargetDithered8 = 4; // The final target has 8 bits, and slow gradients would have bands
const uint TargetDithered10 = 8;

// Paint.MinAlpha: below, a GPU can take a number as 0, or get infinity when it divides by it.
const float MinAlpha = 1.17549435e-38;

struct Paint
{
    vec4 Matrix; // From pixels to the space of the paint: the two columns
    vec2 Offset; // What the matrix adds
    uint Flags;
    uint FirstStop;
    vec4 Start;  // The numbers of the geometry. For a shadow, what the target gets
    vec4 End;    // How many pieces the gradient has. For a shadow, half of its size
};

struct GradientStop
{
    vec4 Color; // The numbers of a shadow or a filter
    float Offset;
};

#ifdef STUDY_UNIFORM_PAINTS
layout(set = 1, binding = 2, std140) uniform PaintBuffer { Paint Paints[32]; };
#else
layout(set = 0, binding = 6, std430) readonly buffer PaintBuffer { Paint Paints[]; };
#endif
layout(set = 0, binding = 7, std430) readonly buffer StopBuffer { GradientStop Stops[]; };

// The same buffer. GradientPieces.WriteRecords writes the pieces of a gradient, and says what is before them. A piece has 4 vectors: see GradientPiece.
layout(set = 0, binding = 7, std430) readonly buffer PieceBuffer { vec4 Pieces[]; };
const uint VectorsOfStop = 2;
const uint VectorsOfPiece = 4;
const uint MaxComparedPieces = 8; // More have a table
const uint CellsOfTable = 256;
const uint VectorsOfTable = 66;

// What the target gets for a color in linear light. Both are multiplied by the alpha.
vec4 ToTarget(vec4 color, uint flags)
{
    uint target = flags >> 16;
    bool isEncoded = (target & TargetEncoded) != 0, isClipped = (target & TargetClipped) != 0;
    if (!isEncoded && !isClipped)
    {
        return color;
    }
    if (color.a < MinAlpha)
    {
        return vec4(0);
    }
    vec3 light = color.rgb / color.a;
    if (isEncoded)
    {
        light = Encode(light);
    }
    if (isClipped)
    {
        light = clamp(light, 0, 1);
    }
    return vec4(light * color.a, color.a);
}

// An ordered pattern of 8 x 8 pixels with the numbers from -63/128 to 63/128, each once. The bits of the order are the lowest ones of x and of x ^ y, in
// turns, and the last one is the most important. The multiplication brings the three of both numbers to their places at once.
float GetPattern(uvec2 pixel)
{
    uint bits = (((pixel.x & 7u) | ((pixel.x ^ pixel.y) & 7u) << 16) * 73u) & (84u | 84u << 16);
    uint order = ((bits | (bits >> 15)) >> 2) & 63u;
    return (float(order) - 31.5) / 64;
}

// How much a step of the final target is at a color, multiplied by its alpha: red, green, blue, and how much more it is at the color over white.
vec4 GetSteps(vec4 color, uint target)
{
    // The steps are equal for the numbers of sRGB. In light, a step is the derivative of Decode. This formula is less than 2 % wrong: GradientPieces.GetStep.
    if ((target & TargetEncoded) != 0)
    {
        return vec4(1, 1, 1, 0);
    }
    vec4 light = vec4(color.rgb, max(max(color.r, color.g), color.b) + (1 - color.a));
    vec4 steps = max(1.7308 * sqrt(light) + 0.6061 * light - 0.0214, vec4(1 / 12.92));
    return vec4(steps.rgb, steps.a - max(max(steps.r, steps.g), steps.b));
}

// Moves a color, multiplied by its alpha, by less than half a step of the final target. So a slow gradient has a pattern there and no bands.
vec4 AddPattern(vec4 color, uint target)
{
    vec4 steps = GetSteps(color, target);
    float pattern = GetPattern(uvec2(gl_FragCoord.xy)) / ((target & TargetDithered8) != 0 ? 255 : 1023);
    vec3 light = color.rgb + pattern * steps.rgb;

    // What is below has larger steps if it is brighter, and black has nothing to take away. The part that is missing goes into the alpha. It is
    // never too much, whatever is below.
    float below = 1 - color.a + pattern * steps.a + min(min(min(light.r, light.g), light.b), 0);
    return vec4(clamp(light, 0, 1), clamp(1 - below, 0, 1));
}

// Where a place of a gradient is between its start (0) and its end (1).
float GetPlaceInGradient(float place, uint spread)
{
    if (spread == SpreadRepeat)
    {
        return place > 0 ? place - ceil(place) + 1 : place - floor(place); // At each end, the last color wins over the first one
    }
    return clamp(spread == SpreadReflect ? abs(place - 2 * round(place * 0.5)) : place, 0, 1);
}

// The place of a point between two circles: the largest one whose circle goes through the point. Returns whether there is one.
// The first center is (0, 0), the second one (length, 0), and both radii differ by growth. The factor is length^2 - growth^2.
bool GetPlaceBetweenCircles(vec2 point, vec4 circles, out float place)
{
    float way = circles.x, growth = circles.y, radius = circles.z, factor = circles.w;
    point = clamp(point, -1e15, 1e15); // Its square is no infinity

    // factor * place^2 - 2 * middle * place + rest = 0. This form of the discriminant loses no digits.
    float middle = point.x * way + radius * growth, rest = dot(point, point) - radius * radius;
    if (factor == 0 && middle == 0)
    {
        // The circles touch in one point, and this is the line across it. The point itself is on all of them.
        place = growth > 0 ? 1 : -radius / growth;
        return point.y == 0;
    }
    float discriminant = growth * point.x + way * radius;
    discriminant = discriminant * discriminant - factor * point.y * point.y;
    if (discriminant < 0)
    {
        return false;
    }
    float root = sqrt(discriminant), sum = middle < 0 ? middle - root : middle + root;
    float second = sum != 0 ? rest / sum : 0, first = factor != 0 ? sum / factor : second;
    float large = max(first, second), small = min(first, second);
    if (factor < 0)
    {
        place = growth > 0 ? large : small; // One circle is in the other, so only one of both radii is positive
        return true;
    }
    place = radius + growth * large >= 0 ? large : small;
    return radius + growth * place >= 0;
}

// The angle of a point around (0, 0) in turns, from 0 to 1, clockwise from the axis of x. The polynomial is the angle up to 45 degrees, with an error of 6e-8
// turns. The one of atan can be larger, and is another one on each GPU.
float GetTurns(vec2 point)
{
    vec2 size = abs(point);
    float large = max(size.x, size.y), ratio = large > 0 ? min(size.x, size.y) / large : 0, square = ratio * ratio;
    float turns = ((((((0.00108412905 * square - 0.00534827333) * square + 0.012672496) * square - 0.0210615154) * square + 0.0315251169) * square
        - 0.0530262381) * square + 0.159154324) * ratio;
    turns = size.y > size.x ? 0.25 - turns : turns;
    turns = point.x < 0 ? 0.5 - turns : turns;
    return point.y < 0 ? 1 - turns : turns;
}

// Whether all gradients of a draw call have one piece, as most with two stops. A large area knows it, and then there is no search.
layout(constant_id = 3) const bool HasOnePiece = false;

// The first vector of the piece for a place: the last one that begins there or before, or else the first one.
uint FindPiece(uint first, uint count, float place)
{
    if (HasOnePiece || count == 1)
    {
        return first;
    }
    if (count <= MaxComparedPieces)
    {
        vec4 isBehind = vec4(greaterThanEqual(vec4(place), Pieces[first])) + vec4(greaterThanEqual(vec4(place), Pieces[first + 1]));
        return first + 2 + min(uint(dot(isBehind, vec4(1))), count - 1) * VectorsOfPiece;
    }
    uint low = 0, high = 0, pieces = first + VectorsOfTable;
    if (place >= 0)
    {
        uint cell = uint(min(place * CellsOfTable, CellsOfTable - 1));
        low = uint(Pieces[first + (cell >> 2)][cell & 3u]);
        high = uint(Pieces[first + ((cell + 1) >> 2)][(cell + 1) & 3u]);
    }
    while (low < high)
    {
        uint middle = (low + high + 1) >> 1;
        if (Pieces[pieces + middle * VectorsOfPiece + 2].w <= place)
        {
            low = middle;
        }
        else
        {
            high = middle - 1;
        }
    }
    return pieces + low * VectorsOfPiece;
}

// Whether the draws can have an effect: a shadow, or a layer with a filter. The code for it would make all other shapes slower, so effects have a pipeline
// of their own.
layout(constant_id = 2) const bool HasEffects = true;

// The place of a pixel in the space of a paint.
vec2 GetPosition(Paint paint, vec2 pixel)
{
    return mat2(paint.Matrix.xy, paint.Matrix.zw) * pixel + paint.Offset;
}

// What the target gets for a gradient, multiplied by its alpha and by an opacity.
vec4 GetColorOfGradient(Paint paint, uint kind, vec2 pixel, float opacity)
{
    vec2 position = GetPosition(paint, pixel);
    float place = position.x;
    if (kind == PaintCircleStops)
    {
        place = length(clamp(position, -1e15, 1e15)) * paint.Start.x + paint.Start.y;
    }
#ifndef STUDY_LEAN_GRADIENTS
    else if (kind == PaintRadialStops)
    {
        if (!GetPlaceBetweenCircles(position, paint.Start, place))
        {
            return vec4(0);
        }
    }
#endif
    else if (kind == PaintSweepStops)
    {
        place = GetTurns(position) * paint.Start.x + paint.Start.y;
    }
    uint spread = (paint.Flags >> 8) & 0xFu, target = paint.Flags >> 16;

    // Two stops at the start are a hard change there, which a place before it must not see.
#ifndef STUDY_LEAN_GRADIENTS
    place = spread == SpreadPad ? place : GetPlaceInGradient(place, spread);
#endif

    uint piece = FindPiece(paint.FirstStop * VectorsOfStop, uint(paint.End.x), place);
    vec4 color0 = Pieces[piece], color1 = Pieces[piece + 1], color2 = Pieces[piece + 2], color3 = Pieces[piece + 3];
    float share = (place - color2.w) * color3.w;
    share = share > 0 ? min(share, 1) : 0; // Also if it is no number
    vec4 color = vec4(((color3.rgb * share + color2.rgb) * share + color1.rgb) * share + color0.rgb, color1.a * share + color0.a);
    if ((target & TargetClipped) != 0)
    {
        color.rgb = clamp(color.rgb, 0, color.a);
    }
    color *= opacity;
#ifdef STUDY_NO_PATTERN
    return color;
#endif

    // At 0 and 1, the color does not change any more, or another piece begins.
    return share > 0 && share < 1 && (target & (TargetDithered8 | TargetDithered10)) != 0 ? AddPattern(color, target) : color;
}

// What the target gets for a shadow, multiplied by its alpha and by an opacity.
vec4 GetColorOfShadow(Paint paint, uint kind, vec2 pixel, float opacity)
{
    uint target = paint.Flags >> 16;
    float share = GetShadow(GetPosition(paint, pixel), paint.End.xy, Stops[paint.FirstStop].Color, Stops[paint.FirstStop + 1].Color);
    vec4 color = paint.Start * (kind == PaintInnerShadow ? 1 - share : share) * opacity;
    return share > 0 && share < 1 && (target & (TargetDithered8 | TargetDithered10)) != 0 ? AddPattern(color, target) : color;
}

// Whether a paint of the frame is not one color. Without this constant, all other pixels would take 1 to 5 % longer.
layout(constant_id = 0) const bool HasPaints = true;

#ifdef HAS_IMAGES
#include "Image.glsl"
#include "Filter.glsl"

vec4 GetColorOfImage(uint index, uint kind, vec2 pixel)
{
    if (HasEffects && kind == PaintFilteredLayer)
    {
        return GetColorOfFilter(Filters[index], pixel);
    }
#ifdef STUDY_ONLY_LAYERS
    return texelFetch(TEXTURE(Images[index].Texture), ivec2(gl_FragCoord.xy + Images[index].Offset), 0);
#endif
#ifndef STUDY_NO_LAYERS
    if (kind == PaintLayer)
    {
        return texelFetch(TEXTURE(Images[index].Texture), ivec2(gl_FragCoord.xy + Images[index].Offset), 0);
    }
#endif
#ifdef STUDY_PLAIN_IMAGES
    return ReadImage(Images[index], pixel);
#else
    if (kind == PaintImageInParts)
    {
        // The part in which the middle of the pixel is.
        Paint parts = Paints[index];
        vec2 position = mat2(parts.Matrix.xy, parts.Matrix.zw) * pixel + parts.Offset;
        uvec2 part = uvec2(greaterThanEqual(position, parts.Start.xy)) + uvec2(greaterThanEqual(position, parts.Start.zw));
#ifdef IS_AREA
        // Not the variable of all other images: with it, the compiler thinks that each pixel of an area can have another image, and reads it for each one.
        uint indexOfPart = parts.FirstStop + part.x + part.y * 3;
        return ToTarget(ReadImage(Images[indexOfPart], pixel), Images[indexOfPart].Flags);
#else
        index = parts.FirstStop + part.x + part.y * 3;
#endif
    }
    return ToTarget(ReadImage(Images[index], pixel), Images[index].Flags);
#endif
}
#endif

// The color of a draw, or the one of its paint at this pixel. Only in a fragment shader.
vec4 GetColor(vec4 color)
{
#ifdef STUDY_SALT
    if (StudySalt != 0)
    {
        color.b += gl_FragCoord.x * StudySalt; // With the pixel, because a compiler moves a sum of flat inputs to the vertex shader
    }
#endif
    if (!(HasPaints && color.a < 0))
    {
        return color;
    }
    uint index = uint(color.x), kind = Paints[index].Flags & 0xFFu;
    vec2 pixel = gl_FragCoord.xy - color.yz; // In the page of a layer, the target is somewhere else
#ifdef HAS_IMAGES
#ifndef STUDY_NO_GRADIENTS
    if (kind >= PaintImage)
#endif
    {
        uint target = Paints[index].Flags >> 16;
        vec4 image = GetColorOfImage(index, kind, pixel) * -color.a;

#ifdef STUDY_NO_LAYERS
        return image;
#endif
#ifdef STUDY_ONLY_LAYERS
        return image.a > 0 && (target & (TargetDithered8 | TargetDithered10)) != 0 ? AddPattern(image, target) : image;
#endif
        // With kind >= PaintLayer, plain layers took 10 % more time on a Mac: the compiler must see that the code above has asked the same.
        bool isLayer = kind == PaintLayer || (HasEffects && kind == PaintFilteredLayer);
        return isLayer && image.a > 0 && (target & (TargetDithered8 | TargetDithered10)) != 0 ? AddPattern(image, target) : image;
    }
#endif
#ifndef STUDY_NO_GRADIENTS
    return HasEffects && kind >= PaintShadow ? GetColorOfShadow(Paints[index], kind, pixel, -color.a) : GetColorOfGradient(Paints[index], kind, pixel, -color.a);
#endif
}
