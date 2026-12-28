#ifndef ROUNDING
#define ROUNDING

// State which products and sums belong together. GLSL treats fma consumed by a precise
// variable as one operation. SPIR-V GLSL.std.450 Fma can still round once or twice. We rely
// on a driver making the same choice for the same inputs across pipelines. Keep precise
// inside these helpers so it does not also constrain the expressions that supply the inputs.
float MultiplyAdd(float a, float b, float c) { precise float result = fma(a, b, c); return result; }
vec3 MultiplyAdd(vec3 a, vec3 b, vec3 c) { precise vec3 result = fma(a, b, c); return result; }
vec4 MultiplyAdd(vec4 a, vec4 b, vec4 c) { precise vec4 result = fma(a, b, c); return result; }

// Isolate a single division. Its inputs and the operations on its result are ordered
// by the caller, so there is no other operation here to fuse or reassociate. As for sqrt,
// Vulkan allows a few ulps. We rely on one GPU returning the same result for the same inputs.
float Reciprocal(float x) { return 1.0 / x; }
vec2 Reciprocal(vec2 x) { return vec2(1.0) / x; }

// A quotient that is right to the last bit, from x * reciprocal of the divisor. GPUs of AMD and NVIDIA divide in that way too, and then 5 / 13 or 41 / 41
// can be the number beside the right one. What is left of x after the division tells how far. Both have to be far from 0 and from the largest float.
float CorrectQuotient(float quotient, float x, float divisor, float reciprocal)
{
    return MultiplyAdd(MultiplyAdd(-quotient, divisor, x), reciprocal, quotient);
}

vec4 CorrectQuotient(vec4 quotient, vec4 x, float divisor, float reciprocal)
{
    return MultiplyAdd(MultiplyAdd(-quotient, vec4(divisor), x), vec4(reciprocal), quotient);
}

// Start at the nearer texel so the other cannot cancel it at an endpoint. Equal texels
// give a zero difference, even with separate rounding. The difference fits in a float
// for image and layer samples, whose textures have at most 16 bits per component.
vec4 MixColors(vec4 a, vec4 b, float t)
{
    vec4 start = t < 0.5 ? a : b;
    precise float share = t < 0.5 ? t : t - 1;
    precise vec4 delta = b - a;
    return MultiplyAdd(delta, vec4(share), start);
}

// What a texture with 8 bits stores. Vulkan lets a device take either of the two nearest numbers, so it gets numbers that need no rounding.
vec4 RoundTo8Bits(vec4 numbers)
{
    return floor(clamp(numbers, 0, 1) * 255 + 0.5) / 255;
}

// How much of a pixel a byte covers. The coverage of a path comes from its edges, from the bytes of a tile or from the atlas, and that can change
// from one frame to the next, or between a frame and a part of it. All three go through this function, so the pixels stay the same: Vulkan wants the
// nearest number for a product, but not for a division, for unpackUnorm4x8 or for what a texture gives back. There, the last bit can differ, and then
// a few pixels round to another step.
float GetCoverageOfByte(uint value)
{
    precise float coverage = float(value) * (1.0 / 255);
    return coverage;
}

float RoundCoverage(float coverage)
{
    return GetCoverageOfByte(uint(clamp(coverage, 0, 1) * 255 + 0.5));
}

// What a texture with 16-bit floats stores: the first 10 of the 23 bits after the point. A device that cuts off the others would make a picture darker
// each time it is written.
vec4 RoundTo16Bits(vec4 numbers)
{
    return uintBitsToFloat((floatBitsToUint(numbers) + 0x1000u) & 0xFFFFE000u);
}

#endif
