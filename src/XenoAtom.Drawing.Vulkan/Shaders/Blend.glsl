// The blend modes for shapes. InTile and the other inputs are the ones of ShapeColor.glsl, which includes this.
// With HAS_SECOND_COLOR, the GPU mixes, and the second color says how much of the target stays. Without it, the shader mixes the source with a
// copy of the target, and nothing is blended after it.

layout(push_constant) uniform BlendConstants
{
    layout(offset = 16) int Mode; // A BlendMode
    layout(offset = 20) int IsFirst; // Whether nothing is below yet. Then there is no copy.
};

const int ModeClear = 1;
const int ModeSource = 2;
const int ModeDestinationOver = 4;
const int ModeSourceIn = 5;
const int ModeDestinationIn = 6;
const int ModeSourceOut = 7;
const int ModeDestinationOut = 8;
const int ModeSourceAtop = 9;
const int ModeDestinationAtop = 10;
const int ModeXor = 11;
const int ModePlus = 12;
const int ModeMultiply = 13;
const int ModeScreen = 14;
const int ModeOverlay = 15;
const int ModeDarken = 16;
const int ModeLighten = 17;
const int ModeColorDodge = 18;
const int ModeColorBurn = 19;
const int ModeHardLight = 20;
const int ModeSoftLight = 21;
const int ModeDifference = 22;
const int ModeExclusion = 23;
const int ModeHue = 24;
const int ModeSaturation = 25;
const int ModeColor = 26;
const int ModeLuminosity = 27;

#ifdef HAS_SECOND_COLOR

// The factor of what is below, for a source that covers a share of the pixel.
vec4 GetRest(vec4 color, float coverage)
{
    switch (Mode)
    {
        case ModeDestinationIn:
        case ModeDestinationAtop:
            return vec4(1 - coverage * (1 - color.a));
        case ModeMultiply:
            return vec4(1 - coverage * (color.a - color.rgb), 1);
        default:
            return vec4(1 - coverage); // Clear, Source, SourceIn, SourceOut
    }
}

#else

layout(set = 2, binding = 0) uniform texture2D Below;

float GetLuminosity(vec3 color)
{
    return dot(color, vec3(0.3, 0.59, 0.11));
}

float GetSmallest(vec3 color)
{
    return min(color.r, min(color.g, color.b));
}

float GetLargest(vec3 color)
{
    return max(color.r, max(color.g, color.b));
}

// Moves the color to a luminosity. What is then outside of 0 to 1 goes towards gray.
vec3 SetLuminosity(vec3 color, float luminosity)
{
    color += luminosity - GetLuminosity(color);
    float smallest = GetSmallest(color), largest = GetLargest(color);
    if (smallest < 0)
    {
        color = luminosity + (color - luminosity) * luminosity / max(luminosity - smallest, 1e-6);
    }
    if (largest > 1)
    {
        color = luminosity + (color - luminosity) * (1 - luminosity) / max(largest - luminosity, 1e-6);
    }
    return color;
}

vec3 SetSaturation(vec3 color, float saturation)
{
    float smallest = GetSmallest(color), range = GetLargest(color) - smallest;
    return range > 0 ? (color - smallest) * saturation / range : vec3(0);
}

float GetSaturation(vec3 color)
{
    return GetLargest(color) - GetSmallest(color);
}

vec3 MixHardLight(vec3 source, vec3 below)
{
    return mix(1 - 2 * (1 - source) * (1 - below), 2 * source * below, lessThanEqual(source, vec3(0.5)));
}

vec3 MixSoftLight(vec3 source, vec3 below)
{
    vec3 light = mix(sqrt(below), ((16 * below - 12) * below + 4) * below, lessThanEqual(below, vec3(0.25)));
    return below + (2 * source - 1) * mix(light - below, below * (1 - below), lessThanEqual(source, vec3(0.5)));
}

// What two colors without their alpha give where both are.
vec3 Mix(vec3 source, vec3 below)
{
    // These also mix numbers below 0 and above 1. For the others, such numbers have no meaning.
    switch (Mode)
    {
        case ModeDarken: return min(source, below);
        case ModeLighten: return max(source, below);
        case ModeDifference: return abs(source - below);
    }
    source = clamp(source, 0, 1);
    below = clamp(below, 0, 1);
    switch (Mode)
    {
        case ModeOverlay: return MixHardLight(below, source);
        case ModeHardLight: return MixHardLight(source, below);
        case ModeSoftLight: return MixSoftLight(source, below);
        case ModeColorDodge: return mix(min(below / max(1 - source, 1e-6), 1), vec3(0), lessThanEqual(below, vec3(0)));
        case ModeColorBurn: return mix(1 - min((1 - below) / max(source, 1e-6), 1), vec3(1), greaterThanEqual(below, vec3(1)));
        case ModeHue: return SetLuminosity(SetSaturation(source, GetSaturation(below)), GetLuminosity(below));
        case ModeSaturation: return SetLuminosity(SetSaturation(below, GetSaturation(source)), GetLuminosity(below));
        case ModeColor: return SetLuminosity(source, GetLuminosity(below));
        case ModeLuminosity: return SetLuminosity(below, GetLuminosity(source));
        default: return source;
    }
}

// What a pixel has after it. Both colors are multiplied by their alpha.
vec4 Blend(vec4 source, float coverage)
{
    vec4 below = IsFirst != 0 ? vec4(0) : texelFetch(Below, ivec2(gl_FragCoord.xy), 0);
    vec4 result;
    switch (Mode)
    {
        case ModeClear: result = vec4(0); break;
        case ModeSource: result = source; break;
        case ModeSourceIn: result = source * below.a; break;
        case ModeSourceOut: result = source * (1 - below.a); break;
        case ModeDestinationIn: result = below * source.a; break;
        case ModeDestinationAtop: result = source * (1 - below.a) + below * source.a; break;

        // The alphas cancel out. Without them, the product of two finite colors can be too large.
        case ModeMultiply: result = source * (1 - below.a) + below * (1 - source.a) + source * below; break;
        default:
            result = source * (1 - below.a) + below * (1 - source.a);
            if (source.a > 0 && below.a > 0)
            {
                result += source.a * below.a * vec4(Mix(source.rgb / source.a, below.rgb / below.a), 1);
            }
            break;
    }
    return mix(below, result, coverage);
}

#endif
