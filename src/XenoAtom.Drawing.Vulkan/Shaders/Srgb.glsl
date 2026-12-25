// The curve of sRGB, between linear light and the numbers of #rrggbb.

// Numbers below 0 belong to colors outside of sRGB, and both functions are symmetric there.
vec3 Encode(vec3 color)
{
    vec3 value = abs(color);
    return sign(color) * mix(1.055 * pow(value, vec3(1 / 2.4)) - 0.055, value * 12.92, lessThanEqual(value, vec3(0.0031308)));
}

vec3 Decode(vec3 color)
{
    vec3 value = abs(color);
    return sign(color) * mix(pow((value + 0.055) / 1.055, vec3(2.4)), value / 12.92, lessThanEqual(value, vec3(0.04045)));
}
