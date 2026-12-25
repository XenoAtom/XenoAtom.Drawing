// The weight of a text. Who includes this file includes Paint.glsl first.

// The difference between the light of two values of sRGB, divided by the difference of the values. The light of a value v is nearly
// 0.0125 v + 0.6822 v^2 + 0.3053 v^3.
float GetSlopeOfLight(float a, float b)
{
    return 0.012522878 + 0.682171111 * (a + b) + 0.305306011 * (a * a + a * b + b * b);
}

// Where linear light is mixed, dark text gets thinner than people know it, and bright text bolder. This gives the coverage with which it looks as
// if the numbers of sRGB were mixed. That depends on what is below the text, which nobody knows here. So it is right over the opposite: white
// below black, black below white, and for a gray in the middle nothing changes. A pixel that is covered completely, or not at all, stays as it is.
// The color is linear light, multiplied by its alpha.
float GetWeightedCoverage(float coverage, vec4 color, float strength)
{
    float light = clamp(dot(color.rgb, vec3(0.2126, 0.7152, 0.0722)) / max(color.a, MinAlpha), 0, 1);
    float text = 1.15 * sqrt(light) - 0.15 * light, ground = 1 - text; // As values of sRGB, up to 0.025
    return coverage * mix(1, GetSlopeOfLight(mix(ground, text, coverage), ground) / GetSlopeOfLight(text, ground), strength);
}
