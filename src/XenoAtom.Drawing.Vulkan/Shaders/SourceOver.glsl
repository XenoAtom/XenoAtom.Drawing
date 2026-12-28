// A target with a few bits can omit the destination term when the source is nearly opaque,
// or keep the whole destination when it is nearly transparent. On AMD RB+ the cutoff is
// half an 8-bit step or three quarters of a 10-bit step. Make that decision per pixel,
// after opacity, the pattern and coverage, so that a partial frame makes the same choice.
layout(constant_id = 8) const uint BlendBits = 0;

// For LCD text each channel has its own weight.
vec4 GetBlendAlpha(vec4 alpha)
{
    if (BlendBits == 0)
    {
        return alpha;
    }

    // A weight of more than half a step must still count. At 10 bits dropping three quarters
    // of a step would darken white drawn over white. Move such weights out of the skip range.
    float limit = BlendBits == 8 ? 0.5 / 255 : 0.5 / 1023;
    // A half export must not put a weight back in the ambiguous range. These are the first
    // representable halves strictly inside the two cutoffs, also for truncation toward zero.
    float first = BlendBits == 8 ? 1029.0 / 524288 : 1538.0 / 2097152;
    float last = 1 - (BlendBits == 8 ? 5.0 : 2.0) / 2048;
    // At exactly half a step a product can round up, so its alpha must not be forced to zero.
    vec4 weight = mix(clamp(alpha, first, last), vec4(0), lessThan(alpha, vec4(limit)));
    return mix(weight, vec4(1), greaterThanEqual(alpha, vec4(1 - limit)));
}

vec4 ForSourceOver(vec3 light, inout vec4 alpha)
{
    if (BlendBits != 0)
    {
        vec3 original = alpha.rgb;
        alpha = GetBlendAlpha(alpha);
        // Keep bounded products within the new alpha if the half-export guard lowered it.
        // Products that already exceeded alpha can carry additive light or a pattern.
        light = mix(min(light, alpha.rgb), light, greaterThan(light, original));
    }
    return vec4(light, alpha.a);
}

vec4 ForSourceOver(vec4 color)
{
    vec4 alpha = vec4(color.a);
    return ForSourceOver(color.rgb, alpha);
}
