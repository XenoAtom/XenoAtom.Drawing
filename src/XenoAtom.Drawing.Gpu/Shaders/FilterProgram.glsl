// A pass of the graph of a filter that changes each pixel for itself, or mixes the ones of two pictures. The files with images include it.
#include "Shared.glsl"

layout(location = 0) flat in vec4 InColor;

layout(location = 0) out vec4 OutColor;

#include "Paint.glsl"
#include "BlendModes.glsl"

// The picture of the second read. The first one is among the images. So this also works without an array of textures.
layout(set = 2, binding = 0) uniform texture2D SecondPicture;

// The operations of FilterOperation.
const uint OperationRead = 0;
const uint OperationMatrix = 1;
const uint OperationEncode = 2;
const uint OperationDecode = 3;
const uint OperationTint = 4;
const uint OperationOver = 5;
const uint OperationClamp = 6;
const uint OperationRepeat = 7;
const uint OperationMirror = 8;
const uint OperationFlood = 9;
const uint OperationCut = 10;
const uint OperationCurves = 11;
const uint OperationBlend = 12;
const uint OperationArithmetic = 13;
const uint OperationTurn = 14;
const uint OperationEncodeDisplayP3 = 15;
const uint OperationDecodeDisplayP3 = 16;
const uint OperationCutColor = 17;

// The kinds of ColorCurveKind. A line is the default.
const uint CurvePower = 2;
const uint CurveTable = 3;
const uint CurveSteps = 4;

// The numbers of ColorCurve.
const float NearStep = 1.0 / 2048;
const float LargestPower = 1e18;

// The pixel whose color this one gets.
vec2 Place;

// The same as FilterTiles.GetPixel. The area has whole pixels, so the center of one stays a center.
vec2 GetPlaceInArea(vec4 area, uint operation)
{
    vec2 size = area.zw - area.xy, place = Place - area.xy;
    if (operation == OperationClamp)
    {
        return area.xy + clamp(place, vec2(0.5), size - 0.5);
    }
    vec2 period = operation == OperationMirror ? 2 * size : size;
    place -= floor(place / period) * period;
    return area.xy + min(place, 2 * size - place);
}

// The same as ReadLayer and ReadPixel for one of the two pictures.
vec4 ReadPicture(bool isSecond, Filter layer, vec2 place)
{
    place = clamp(place + layer.Step * (0.25 / PlacesPerPixel), layer.Limits.xy, layer.Limits.zw);
    return isSecond ? textureLod(sampler2D(SecondPicture, ImageSampler), place / textureSize(SecondPicture, 0), 0)
        : textureLod(SAMPLED_TEXTURE(layer.Texture), place / textureSize(TEXTURE(layer.Texture), 0), 0);
}

vec4 ReadPixelOfPicture(bool isSecond, Filter layer, vec2 place)
{
    ivec2 pixel = ivec2(clamp(place, layer.Limits.xy, layer.Limits.zw));
    return isSecond ? texelFetch(SecondPicture, pixel, 0) : texelFetch(TEXTURE(layer.Texture), pixel, 0);
}

// The four pixels around a place, or the two in the direction in which the picture is moved. The place is a multiple of 1/256, so the shares are exact. With a
// sampler they are not on each device (see ReadLayer), and what follows can make an almost empty pixel opaque: then it shows the error of a very small share.
vec4 ReadBetweenPixels(bool isSecond, Filter layer, vec2 place)
{
    vec2 first = floor(place - 0.5) + 0.5, next = first + layer.Step, share = place - first;
    return MixColors(
        MixColors(ReadPixelOfPicture(isSecond, layer, first), ReadPixelOfPicture(isSecond, layer, vec2(next.x, first.y)), share.x),
        MixColors(ReadPixelOfPicture(isSecond, layer, vec2(first.x, next.y)), ReadPixelOfPicture(isSecond, layer, next), share.x), share.y);
}

// In each direction, a picture can be moved by a part of a pixel, or be halved. Then the spline of GetBlurredColor makes it smooth.
vec4 GetPicture(bool isSecond, Filter layer)
{
    vec2 place = Place * layer.Scale + layer.Offset;
    if (layer.Step == vec2(0))
    {
        return ReadPixelOfPicture(isSecond, layer, place);
    }
    vec2 isHalved = vec2(notEqual(layer.Scale, vec2(1)));
    if (isHalved == vec2(0))
    {
        return ReadBetweenPixels(isSecond, layer, place);
    }
    if ((layer.Reserved0 & FilterFastBlur) != 0)
    {
        return ReadPicture(isSecond, layer, RoundPlace(place));
    }
    vec2 near, far, high;
    GetSpline(place, isHalved, near, far, high);
    return MixColors(
        MixColors(ReadPicture(isSecond, layer, near), ReadPicture(isSecond, layer, vec2(far.x, near.y)), high.x),
        MixColors(ReadPicture(isSecond, layer, vec2(near.x, far.y)), ReadPicture(isSecond, layer, far), high.x), high.y);
}

vec4 ConvertColor(vec4 color, bool isEncoded)
{
    vec3 light = color.a < MinAlpha ? vec3(0) : color.rgb / color.a;
    return vec4((isEncoded ? Encode(clamp(light, -MaxLight, MaxLight)) : Decode(light)) * color.a, color.a);
}

vec4 ConvertDisplayP3(vec4 color, bool isEncoded)
{
    vec3 light = color.a < MinAlpha ? vec3(0) : color.rgb / color.a;
    return vec4((isEncoded ? Encode(clamp(SrgbToDisplayP3 * light, -MaxLight, MaxLight)) : DisplayP3ToSrgb * Decode(light)) * color.a, color.a);
}

// One of the values of a table. Each item has four.
float GetValueOfTable(uint first, float index)
{
    uint i = uint(index);
    return Stops[first + i / 4].Color[i % 4];
}

// Changes one number with the curve in an item.
float ApplyCurve(uint first, uint index, float number)
{
    vec4 curve = Stops[first + index].Color;
    uint values = first + uint(curve.z);
    float last = curve.y - 1;
    precise float value;
    number = clamp(number, 0, 1);
    switch (uint(curve.x))
    {
        case CurvePower:
            value = min(number == 1 ? 1 : number > 0 ? pow(number, curve.z) : curve.z > 0 ? 0 : LargestPower, LargestPower) * curve.y + curve.w; // An infinite power times 0 is no number
            break;
        case CurveTable:
            float place = number * last, start = min(floor(place), max(last - 1, 0));
            // The difference between the two entries can lose the smaller one entirely.
            float share = place - start;
            value = GetValueOfTable(values, start) * (1 - share) + GetValueOfTable(values, min(start + 1, last)) * share;
            break;
        case CurveSteps:
            value = GetValueOfTable(values, min(floor((number + NearStep) * curve.y), last));
            break;
        default:
            value = number * curve.y + curve.z;
            break;
    }
    return clamp(value, 0, 1);
}

// Each of the four numbers has its curve. As with a matrix, the color of a pixel below one step of 8 bits counts in proportion if the curves show it.
vec4 ApplyCurves(vec4 color, uint first)
{
    vec3 light = color.a < MinAlpha ? vec3(0) : color.rgb / color.a;
    // A quotient a little below one can miss the last entry of a steep curve.
    light = mix(light, vec3(color.a >= MinAlpha ? 1 : 0), equal(color.rgb, vec3(color.a)));
    light *= Stops[first].Color.y != 0 ? min(color.a * 255, 1) : 1;
    return vec4(ApplyCurve(first, 1, light.r), ApplyCurve(first, 2, light.g), ApplyCurve(first, 3, light.b), 1) * ApplyCurve(first, 4, color.a);
}

// What a step calculates is cut to what a color can be.
vec4 CutColor(vec4 color)
{
    color.a = clamp(color.a, 0, 1);
    return vec4(clamp(color.rgb, 0, color.a), color.a);
}

// Mixes a color with the one below it. The modes up to Xor only choose parts of both.
vec4 BlendColors(int mode, vec4 source, vec4 below)
{
    switch (mode)
    {
        case ModeSourceIn: return source * below.a;
        case ModeDestinationIn: return below * source.a;
        case ModeSourceOut: return source * (1 - below.a);
        case ModeDestinationOut: return below * (1 - source.a);
        case ModeSourceAtop: return source * below.a + below * (1 - source.a);
        case ModeDestinationAtop: return source * (1 - below.a) + below * source.a;
        case ModeXor: return source * (1 - below.a) + below * (1 - source.a);
        case ModePlus: return CutColor(source + below);
        case ModeScreen: return CutColor(source + below - source * below);
        case ModeExclusion: return CutColor(source + below - source * below * vec4(2, 2, 2, 1));
    }
    vec4 result = source * (1 - below.a) + below * (1 - source.a);
    // Where one of them is empty, the product is 0 with any color. So the time is the same for all pixels.
    result += mode == ModeMultiply ? source * below : source.a * below.a * vec4(Mix(mode, source.rgb / max(source.a, MinAlpha), below.rgb / max(below.a, MinAlpha)), 1);
    return CutColor(result);
}

#ifdef HAS_NEIGHBORS
#include "FilterNeighbors.glsl"
#endif

void main()
{
    uint index = uint(InColor.x), first = Filters[index].FirstStop, end = first + Filters[index].Count;

    // The last color, and the one before it. A program never needs more. If two are mixed, one of them is left.
    vec4 color = vec4(0), below = vec4(0);
    Place = gl_FragCoord.xy;
    for (uint i = first; i < end; i++)
    {
        vec4 numbers = Stops[i].Color;
        switch (uint(Stops[i].Offset))
        {
            case OperationRead:
                below = color;
                color = numbers.x < 2 ? GetPicture(numbers.x == 1, Filters[index + uint(numbers.x)]) : vec4(0);
                break;
            case OperationMatrix:
                color = ApplyMatrix(color, i, true);
                i += 4;
                break;
            case OperationEncode:
                color = ConvertColor(color, true);
                break;
            case OperationDecode:
                color = ConvertColor(color, false);
                break;
            case OperationEncodeDisplayP3:
                color = ConvertDisplayP3(color, true);
                break;
            case OperationDecodeDisplayP3:
                color = ConvertDisplayP3(color, false);
                break;
            case OperationCutColor:
                color = CutColor(color);
                break;
            case OperationTint:
                color = numbers * color.a;
                break;
            case OperationOver:
                color += below * (1 - color.a);
                break;
            case OperationClamp:
            case OperationRepeat:
            case OperationMirror:
                Place = GetPlaceInArea(numbers, uint(Stops[i].Offset));
                break;
            case OperationTurn:
                // In the pixels of the target. So a pixel has the same place, rounded to what a sampler knows, wherever the pass is in its page.
                vec4 move = Stops[++i].Color;
                Place -= move.zw;
                Place = RoundPlace(Place.x * numbers.xy + Place.y * numbers.zw + move.xy) + move.zw;
                break;
            case OperationFlood:
                below = color;
                color = numbers;
                break;
            case OperationCut:
                color *= float(all(greaterThan(Place, numbers.xy)) && all(lessThan(Place, numbers.zw)));
                break;
            case OperationCurves:
                color = ApplyCurves(color, i);
                i += uint(numbers.x) - 1;
                break;
            case OperationBlend:
                color = BlendColors(int(numbers.x), color, below);
                break;
            case OperationArithmetic:
                color = CutColor(numbers.x * color * below + numbers.y * color + numbers.z * below + numbers.w);
                break;
#ifdef HAS_NEIGHBORS
            default:
                below = color;
                color = ReadNeighbors(index, i);
                break;
#endif
        }
    }
    OutColor = RoundTo16Bits(color);
}
