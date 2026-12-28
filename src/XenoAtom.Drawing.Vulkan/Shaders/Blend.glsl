// The blend modes for shapes. InTile and the other inputs are the ones of ShapeColor.glsl, which includes this.
// With HAS_SECOND_COLOR, the GPU mixes, and the second color says how much of the target stays. Without it, the shader mixes the source with a
// copy of the target, and nothing is blended after it.

layout(push_constant) uniform BlendConstants
{
    layout(offset = 16) int Mode; // A BlendMode
    layout(offset = 20) int IsFirst; // Whether nothing is below yet. Then there is no copy.
};

#include "BlendModes.glsl"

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
                result += source.a * below.a * vec4(Mix(Mode, source.rgb / source.a, below.rgb / below.a), 1);
            }
            break;
    }
    // A copy of the target can have 32-bit floats. Subtracting opposite extremes can overflow.
    precise vec4 light = below * (1 - coverage) + result * coverage;
    return mix(light, below, equal(below, result));
}

#endif
