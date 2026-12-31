// Reads a finished layer that has a filter. Paint.glsl includes this file after Image.glsl. The structure is the one of GpuFilter.cs.
#include "Rounding.glsl"

// What the last step does with the colors.
const uint FilterMatrix = 1;
const uint FilterOneColor = 2;
const uint FilterLuminanceMask = 4;

// The steps from the numbers of the layer to the ones around it, in this order.
const uint FilterDecodeSrgb = 8;
const uint FilterDecodeDisplayP3 = 16;
const uint FilterEncodeSrgb = 32;
const uint FilterEncodeDisplayP3 = 64;
const uint FilterCut = 128;
const uint FilterConversion = FilterDecodeSrgb | FilterDecodeDisplayP3 | FilterEncodeSrgb | FilterEncodeDisplayP3 | FilterCut;
const uint FilterFastBlur = 256;

// The largest number of a layer.
const float MaxLight = 65504;

struct Filter
{
    vec2 Scale;     // From pixels to the ones that it reads
    vec2 Offset;    // What this adds
    vec2 Step;      // 1 in a direction in which pixels are mixed, and 0 in one in which each pixel is read as it is
    uint Flags;
    uint Texture;   // The place in the array
    vec4 Limits;    // The middle of the first and of the last pixel to read. What is beyond them has their color
    uint FirstStop; // For a step, its taps: the offset, and the weight of each of the two places. For the last one, the matrix and the color
    uint Count;     // The number of taps, or 0 for a copy. For the last one, what to do with the colors
    uint Reserved0;
    uint Reserved1;
};

// The filters are among the paints: this is the same buffer.
layout(set = 0, binding = 6, std430) readonly buffer FilterBuffer { Filter Filters[]; };

// A layer must have the same colors wherever it is in its page. But a place is divided by the size of the page here, and multiplied by it again by the
// device, which can change its last bit. This needs two things, and none of them is enough alone:
// - A GPU rounds the place to 1/256 of a pixel, and Vulkan does not ask it for an exact division. So all places between pixels are multiples of 1/256,
//   and 1/1024 is added: an error of the division is too small to reach another multiple, whether the GPU rounds to the nearest one or down.
// - A driver on the CPU, such as Lavapipe, mixes with all bits of the place, but its division is rounded exactly. LayerTargets.GetExactLength gives the
//   sizes for which nothing is lost then.
// With all bits, the 1/1024 is a little of the next pixel. So it is only added in a direction in which pixels are mixed: in the other one, the step has not
// asked for the next pixel, and a part of a frame does not have it. It also must not go beyond the limits, where this pixel is transparent.
const float PlacesPerPixel = 256;

vec4 ReadLayer(Filter layer, vec2 place)
{
    place = clamp(place + layer.Step * (0.25 / PlacesPerPixel), layer.Limits.xy, layer.Limits.zw);
    return textureLod(SAMPLED_TEXTURE(layer.Texture), place / textureSize(TEXTURE(layer.Texture), 0), 0);
}

vec2 RoundPlace(vec2 place) { return floor(place * PlacesPerPixel + 0.5) / PlacesPerPixel; }

// One pixel.
vec4 ReadPixel(Filter layer, vec2 place)
{
    return texelFetch(TEXTURE(layer.Texture), ivec2(clamp(place, layer.Limits.xy, layer.Limits.zw)), 0);
}

// A step of a blur: the sum of some places, or a single bilinear read for fast 2x2 box halving.
vec4 GetColorOfStep(Filter layer)
{
    vec2 place = gl_FragCoord.xy * layer.Scale + layer.Offset;
    if (layer.Count == 0)
    {
        return layer.Step == vec2(0) ? ReadPixel(layer, place) : ReadLayer(layer, place);
    }
    precise vec4 sum = vec4(0);
    for (uint i = 0; i < layer.Count; i++)
    {
        vec4 tap = Stops[layer.FirstStop + i].Color;
        vec2 offset = tap.xy * layer.Step;
        precise vec4 pair = ReadLayer(layer, place + offset) + ReadLayer(layer, place - offset);
        sum = MultiplyAdd(pair, vec4(tap.z), sum);
    }
    return sum;
}

// The places of a cubic B-spline, in the directions with a 1. Two of its four pixels in a direction are one read. The higher share is the one of the far place.
void GetSpline(vec2 place, vec2 isSmooth, out vec2 near, out vec2 far, out vec2 high)
{
    vec2 whole = floor(place - 0.5), share = place - 0.5 - whole, rest = 1 - share;
    vec2 first = rest * rest * rest / 6, last = share * share * share / 6;
    high = (1 + 3 * share * (1 + share * rest)) / 6 + last;
    vec2 low = 1 - high;
    near = mix(place, whole + 0.5 - RoundPlace(first / low), isSmooth);
    far = mix(place, whole + 1.5 + RoundPlace(last / high), isSmooth);
}

// The finished blur has the size of the target again. Fast blurs read with bilinear filtering; exact blurs use a cubic B-spline.
vec4 GetBlurredColor(Filter layer, vec2 pixel)
{
    vec2 place = pixel * layer.Scale + layer.Offset;
    if (layer.Step == vec2(0))
    {
        return ReadPixel(layer, place);
    }
    if ((layer.Count & FilterFastBlur) != 0)
    {
        // With eight or more halvings the place can fall between sampler steps. Round before the bias.
        return ReadLayer(layer, RoundPlace(place));
    }
    vec2 near, far, high;
    GetSpline(place, layer.Step, near, far, high);
    return MixColors(
        MixColors(ReadLayer(layer, near), ReadLayer(layer, vec2(far.x, near.y)), high.x),
        MixColors(ReadLayer(layer, vec2(near.x, far.y)), ReadLayer(layer, far), high.x), high.y);
}

// Changes a color with the matrix that begins at a stop.
vec4 ApplyMatrix(vec4 color, uint stop, bool isClipped)
{
    // A pixel without a color gets the constants of the matrix.
    precise vec4 light = color.a < MinAlpha ? vec4(0) : vec4(color.rgb / color.a, color.a), constants = Stops[stop + 4].Color;

    // The color of a pixel below one step of 8 bits counts in proportion. Otherwise a matrix that makes an alpha of the color would show all of a pixel
    // that nobody could see before, such as at the end of a blur.
    vec4 visible = vec4(light.rgb * min(color.a * 255, 1), light.a);
    precise float alpha = clamp(dot(visible, Stops[stop + 3].Color) + constants.a, 0, 1);
    light = constants.a >= MinAlpha ? visible : light;
    light.rgb = vec3(dot(light, Stops[stop].Color), dot(light, Stops[stop + 1].Color), dot(light, Stops[stop + 2].Color)) + constants.rgb;
    return vec4(clamp(light.rgb, isClipped ? 0 : -MaxLight, isClipped ? 1 : MaxLight) * alpha, alpha);
}

// Changes the numbers of a color to the ones of another space.
vec4 ConvertSpace(vec4 color, uint steps)
{
    vec3 light = color.a < MinAlpha ? vec3(0) : color.rgb / color.a;
    if ((steps & (FilterDecodeSrgb | FilterDecodeDisplayP3)) != 0)
    {
        light = Decode(light);
    }
    if ((steps & FilterDecodeDisplayP3) != 0)
    {
        light = DisplayP3ToSrgb * light;
    }
    if ((steps & FilterEncodeDisplayP3) != 0)
    {
        light = SrgbToDisplayP3 * light;
    }
    if ((steps & (FilterEncodeSrgb | FilterEncodeDisplayP3)) != 0)
    {
        light = Encode(light);
    }
    bool isCut = (steps & FilterCut) != 0;
    return vec4(clamp(light, isCut ? 0 : -MaxLight, isCut ? 1 : MaxLight) * color.a, color.a);
}

// The color of a pixel of the target. The place of the layer around it changes nothing.
vec4 GetColorOfFilter(Filter layer, vec2 pixel)
{
    vec4 color = GetBlurredColor(layer, pixel);
    uint stop = layer.FirstStop;
    if ((layer.Count & FilterMatrix) != 0)
    {
        color = ApplyMatrix(color, stop, ((layer.Flags >> 16) & TargetClipped) != 0 && (layer.Count & FilterCut) == 0); // The layer can have other colors
        stop += 5;
    }
    if ((layer.Count & FilterLuminanceMask) != 0)
    {
        // The brightness of the color without its alpha, which is not more than 1.
        color *= clamp(dot(color.rgb, vec3(0.2126, 0.7152, 0.0722)) / max(color.a, MinAlpha), 0, 1);
    }
    if ((layer.Count & FilterOneColor) != 0)
    {
        color = Stops[stop].Color * color.a; // It has the numbers around the layer
    }
    else if ((layer.Count & FilterConversion) != 0)
    {
        color = ConvertSpace(color, layer.Count);
    }

    // Another backdrop can read it again. In the last target, the pattern needs all bits.
    return ((layer.Flags >> 16) & (TargetDithered8 | TargetDithered10)) == 0 ? RoundTo16Bits(color) : color;
}
