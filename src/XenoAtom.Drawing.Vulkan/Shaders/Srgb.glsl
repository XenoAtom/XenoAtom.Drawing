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

// Between linear light of Display P3 and linear light of sRGB, column by column (matching ColorSpaceMatrix).
const mat3 DisplayP3ToSrgb = mat3(
    1.2249401762805598, -0.0420569547096881, -0.0196375545903344,
    -0.2249401762805598, 1.0420569547096881, -0.0786360455506319,
    0, 0, 1.0982736001409663);

const mat3 SrgbToDisplayP3 = mat3(
    0.8224619687236455, 0.0331941988504691, 0.0170826307211200,
    0.1775380312763545, 0.9668058011495309, 0.0723974406639619,
    0, 0, 0.9105199286149181);
