// What a texture with 8 bits stores. Vulkan lets a device take either of the two nearest numbers, so it gets numbers that need no rounding.
vec4 RoundTo8Bits(vec4 numbers)
{
    return floor(clamp(numbers, 0, 1) * 255 + 0.5) / 255;
}
