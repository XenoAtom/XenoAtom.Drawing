// How much a pixel gets of a rounded rectangle after a blur with a normal distribution. All lengths are in standard deviations.

// The places and weights of a sum of Gauss and Legendre with 7 nodes.
const float ShadowNodes[7] = float[](-0.94910791, -0.74153119, -0.40584515, 0, 0.40584515, 0.74153119, 0.94910791);
const float ShadowWeights[7] = float[](0.12948497, 0.27970539, 0.38183005, 0.41795918, 0.38183005, 0.27970539, 0.12948497);

// The rows farther away, in standard deviations, count with the width of the last one before them. More reach needs more nodes.
const float ShadowReach = 2.4;

// The share of a normal distribution that is below a value: Abramowitz and Stegun, 7.1.27, with an error of 0.00025.
float GetNormal(float value)
{
    float x = abs(value) * 0.70710678;
    precise float rest = 1 + x * (0.278393 + x * (0.230389 + x * (0.000972 + x * 0.078108)));
    rest *= rest;
    rest = 0.5 / (rest * rest);
    return value < 0 ? rest : 1 - rest;
}

float GetNormal(float from, float to)
{
    return GetNormal(to) - GetNormal(from);
}

// A row of the rectangle, from its middle to the left and to the right, without what the corners take from it. y goes from the start of the
// corners at 0 to the end of the rectangle at the height of the larger corner.
float GetShadowOfRow(float x, float halfWidth, vec4 radius, float height, float y)
{
    vec2 corner = clamp((y - height + radius.zw) / max(radius.zw, 1e-6), 0, 1);
    vec2 cut = radius.xy * (1 - sqrt(1 - corner * corner));
    return GetNormal(x - halfWidth + cut.y, x + halfWidth - cut.x);
}

// The rows of two corners beside each other. radius has the widths of the left and the right one, and their heights.
float GetShadowOfCorners(float x, float y, float halfWidth, vec4 radius, float height)
{
    precise float result = 0;
    float first = clamp(y - ShadowReach, 0, height), end = clamp(y + ShadowReach, 0, height);
    if (first < end)
    {
        // The angle on the larger corner. With it, the width changes smoothly up to the last row. A GPU can round x / x up.
        float from = asin(min(first / height, 1)), to = asin(min(end / height, 1)), middle = (from + to) * 0.5, reach = (to - from) * 0.5;
        for (int i = 0; i < 7; i++)
        {
            precise float angle = middle + reach * ShadowNodes[i];
            float row = height * sin(angle), distance = row - y;
            result += ShadowWeights[i] * exp(-0.5 * distance * distance) * cos(angle) * GetShadowOfRow(x, halfWidth, radius, height, row);
        }
        result *= reach * height * 0.39894228;
    }
    if (first > 0)
    {
        result += GetNormal(-y, first - y) * GetShadowOfRow(x, halfWidth, radius, height, first);
    }
    if (end < height)
    {
        result += GetNormal(end - y, height - y) * GetShadowOfRow(x, halfWidth, radius, height, end);
    }
    return result;
}

// Whether the sum goes over the columns, and not over the rows. The edge near the pixel must be steep across them, or it would need more nodes.
bool IsSumOfColumns(vec2 position, vec2 halfSize, vec4 radiusX, vec4 radiusY)
{
    int corner = position.y < 0 ? (position.x < 0 ? 0 : 1) : (position.x < 0 ? 3 : 2);
    vec2 radius = max(vec2(radiusX[corner], radiusY[corner]), 1e-3), place = abs(position) - halfSize + radius;
    if (place.x <= 0 && place.y <= 0)
    {
        // No corner is near. In a thin shape, it can still be the one on the other side.
        return max(max(radiusX.x, radiusX.y), max(radiusX.z, radiusX.w)) > max(max(radiusY.x, radiusY.y), max(radiusY.z, radiusY.w));
    }

    // The nearest point of the corner's curve decides. One step towards it from the middle of the curve is enough: around the center of the
    // circle that has the same bend there. The point is divided by the radii.
    vec2 center = (radius.x * radius.x - radius.y * radius.y) * vec2(0.35355339, -0.35355339) / radius, way = max(place, 0) - center;
    vec2 nearest = max((way * length(radius * 0.70710678 - center) / max(length(way), 1e-6) + center) / radius, 0);
    return nearest.x * radius.y < nearest.y * radius.x;
}

// A place counts from the middle of the rectangle. The radii are in the order top left, top right, bottom right, bottom left.
float GetShadow(vec2 position, vec2 halfSize, vec4 radiusX, vec4 radiusY)
{
    if (IsSumOfColumns(position, halfSize, radiusX, radiusY))
    {
        position = position.yx;
        halfSize = halfSize.yx;
        vec4 other = radiusX.xwzy;
        radiusX = radiusY.xwzy;
        radiusY = other;
    }
    float top = max(radiusY.x, radiusY.y), bottom = max(radiusY.z, radiusY.w);
    precise float result = GetNormal(position.x - halfSize.x, position.x + halfSize.x) * GetNormal(position.y - halfSize.y + bottom, position.y + halfSize.y - top);
    if (top > 0)
    {
        result += GetShadowOfCorners(position.x, -position.y - halfSize.y + top, halfSize.x, vec4(radiusX.xy, radiusY.xy), top);
    }
    if (bottom > 0)
    {
        result += GetShadowOfCorners(position.x, position.y - halfSize.y + bottom, halfSize.x, vec4(radiusX.wz, radiusY.wz), bottom);
    }

    // A frame ends the shadow at 3 standard deviations, and what is left there would be an edge. So the ends of the curve become 0 and 1.
    return clamp((result - 0.00158) / (1 - 2 * 0.00158), 0, 1);
}
