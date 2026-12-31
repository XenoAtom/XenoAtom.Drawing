// Exact sRGB -> Rec. 2020 matrix (D65), matching ColorSpaceMatrix.SrgbToRec2020.
const mat3 SrgbToRec2020 = mat3(
    0.62740390, 0.06909729, 0.01639144,
    0.32928304, 0.91954040, 0.08801331,
    0.04331307, 0.01136232, 0.89559525);

// Hue-preserving C1 rational highlight roll-off on M = max(R, G, B) in linear Rec. 2020.
// rollOff = (Knee, Peak, D, 1 - D / L). Returns multiplicative scale factor <= 1.
float GetRollOffScale(vec3 linearSrgb, vec4 rollOff)
{
    vec3 rec = SrgbToRec2020 * linearSrgb;
    float m = max(rec.r, max(rec.g, rec.b));
    if (!(m > rollOff.x))
    {
        return 1.0;
    }
    float u = min(m, rollOff.y) - rollOff.x;
    float mapped = rollOff.x + (rollOff.z * u) / (rollOff.z + u * rollOff.w);
    return mapped / m;
}
