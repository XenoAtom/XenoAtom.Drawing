// The weight of a text.

// Where linear light is mixed, dark text gets thinner than people know it, and bright text bolder. This gives the coverage with which it looks as
// if the numbers of sRGB were mixed. That depends on what is below the text, which nobody knows here. So it is right over the opposite: white
// below black, black below white, and for a gray in the middle nothing changes. A pixel that is covered completely, or not at all, stays as it is.
// The light of the text is from 0 to 1.
//
// The light of a value v of sRGB is nearly 0.0125 v + 0.6822 v^2 + 0.3053 v^3. For the difference of the light of two values a and b, divided by
// a - b, this gives 0.0125 + 0.6822 s + 0.3053 (s^2 - a b), where s is a + b. The coverage is multiplied by such a slope from the ground to the
// pixel, divided by the one from the ground to the text.
float GetWeightedCoverage(float coverage, float light, float strength)
{
    float text = 1.15 * sqrt(light) - 0.15 * light, ground = 1 - text; // As values of sRGB, up to 0.025
    float pixel = mix(ground, text, coverage), sum = pixel + ground;
    float slope = 0.012522878 + 0.682171111 * sum + 0.305306011 * (sum * sum - pixel * ground);
    return coverage * mix(1, slope / (1 - 0.305306011 * text * ground), strength);
}
