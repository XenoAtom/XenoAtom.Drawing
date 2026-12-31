// The numbers of BlendMode, and the formulas of the modes that mix two colors.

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
vec3 Mix(int mode, vec3 source, vec3 below)
{
    // These also mix numbers below 0 and above 1. For the others, such numbers have no meaning.
    switch (mode)
    {
        case ModeDarken: return min(source, below);
        case ModeLighten: return max(source, below);
        case ModeDifference: return abs(source - below);
    }
    source = clamp(source, 0, 1);
    below = clamp(below, 0, 1);
    switch (mode)
    {
        case ModeOverlay: return MixHardLight(below, source);
        case ModeHardLight: return MixHardLight(source, below);
        case ModeSoftLight: return MixSoftLight(source, below);
        case ModeColorDodge: return mix(min(below / max(1 - source, 1e-6), 1), vec3(0), lessThanEqual(below, vec3(0)));
        case ModeColorBurn: return mix(1 - min((1 - below) / max(source, 1e-6), 1), vec3(1), greaterThanEqual(below, vec3(1 - 1.0 / 65536))); // White divided by its alpha can be a little less than 1
        case ModeHue: return SetLuminosity(SetSaturation(source, GetSaturation(below)), GetLuminosity(below));
        case ModeSaturation: return SetLuminosity(SetSaturation(below, GetSaturation(source)), GetLuminosity(below));
        case ModeColor: return SetLuminosity(source, GetLuminosity(below));
        case ModeLuminosity: return SetLuminosity(below, GetLuminosity(source));
        default: return source;
    }
}
