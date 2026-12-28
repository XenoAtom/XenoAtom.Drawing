// How much a pixel gets of a rounded rectangle after a blur with a normal distribution. All lengths are in standard deviations.

// The places and weights of a sum of Gauss and Legendre with 7 nodes.
const float ShadowNodes[7] = float[](-0.94910791, -0.74153119, -0.40584515, 0, 0.40584515, 0.74153119, 0.94910791);
const float ShadowWeights[7] = float[](0.12948497, 0.27970539, 0.38183005, 0.41795918, 0.38183005, 0.27970539, 0.12948497);

// The rows farther away, in standard deviations, count with the width of the last one before them. More reach needs more nodes.
const float ShadowReach = 2.4;

// The share of a normal distribution that is below a value: Abramowitz and Stegun, 7.1.27, with an error of 0.00025.
float GetNormal(float value)
{
    precise float x = abs(value) * 0.70710678;
    precise float rest = MultiplyAdd(x, 0.078108, 0.000972);
    rest = MultiplyAdd(x, rest, 0.230389);
    rest = MultiplyAdd(x, rest, 0.278393);
    rest = MultiplyAdd(x, rest, 1.0);
    // Order both squarings. The reciprocal is one operation on that result, with no product
    // to contract. Like sqrt, it must give the same answer on the same GPU in both pipelines.
    // PartialShadows checks this in a float target.
    rest *= rest;
    precise float fourth = rest * rest;
    rest = 0.5 * Reciprocal(fourth);
    rest = value < 0 ? rest : 1 - rest;
    return rest;
}

float GetNormal(float from, float to)
{
    precise float value = GetNormal(to) - GetNormal(from);
    return value;
}

// A row of the rectangle, from its middle to the left and to the right, without what the corners take from it. y goes from the start of the
// corners at 0 to the end of the rectangle at the height of the larger corner.
float GetShadowOfRow(float x, float halfWidth, vec4 radius, float height, float y)
{
    precise vec2 corner = clamp((y - height + radius.zw) * Reciprocal(max(radius.zw, 1e-6)), 0, 1);
    precise vec2 cut = radius.xy * (1 - sqrt(1 - corner * corner));
    precise float left = x - halfWidth + cut.y, right = x + halfWidth - cut.x;
    return GetNormal(left, right);
}

// The rows of two corners beside each other. radius has the widths of the left and the right one, and their heights.
float GetShadowOfCorners(float x, float y, float halfWidth, vec4 radius, float height, float fullRow)
{
    precise float result = 0;
    precise float first = clamp(y - ShadowReach, 0, height), end = clamp(y + ShadowReach, 0, height);
    if (first < end)
    {
        // The angle on the larger corner. With it, the width changes smoothly up to the last row. A GPU can round x / x up.
        float inverse = Reciprocal(max(height, 1.17549435e-38));
        precise float from = asin(min(first * inverse, 1)), to = asin(min(end * inverse, 1));
        precise float middle = (from + to) * 0.5, reach = (to - from) * 0.5;
        for (int i = 0; i < 7; i++)
        {
            precise float angle = MultiplyAdd(reach, ShadowNodes[i], middle);
            precise float row = height * sin(angle), distance = row - y;
            precise float weight = ShadowWeights[i] * exp(-0.5 * distance * distance) * cos(angle);
            result = MultiplyAdd(weight, GetShadowOfRow(x, halfWidth, radius, height, row), result);
        }
        result *= reach * height * 0.39894228;
    }
    if (first > 0)
    {
        result = MultiplyAdd(GetNormal(-y, first - y), GetShadowOfRow(x, halfWidth, radius, height, first), result);
    }
    if (end < height)
    {
        // At row zero neither corner cuts the row, so its shadow is the one between the corners.
        float row = fullRow;
        if (end != 0)
        {
            row = GetShadowOfRow(x, halfWidth, radius, height, end);
        }
        result = MultiplyAdd(GetNormal(end - y, height - y), row, result);
    }
    return result;
}

// Whether the sum goes over the columns, and not over the rows. The edge near the pixel must be steep across them, or it would need more nodes.
bool IsSumOfColumns(vec2 position, vec2 halfSize, vec4 radiusX, vec4 radiusY)
{
    int corner = position.y < 0 ? (position.x < 0 ? 0 : 1) : (position.x < 0 ? 3 : 2);
    precise vec2 radius = max(vec2(radiusX[corner], radiusY[corner]), 1e-3), place = abs(position) - halfSize + radius;
    if (place.x <= 0 && place.y <= 0)
    {
        // No corner is near. In a thin shape, it can still be the one on the other side.
        return max(max(radiusX.x, radiusX.y), max(radiusX.z, radiusX.w)) > max(max(radiusY.x, radiusY.y), max(radiusY.z, radiusY.w));
    }

    if (radius.x == radius.y)
    {
        // On a circle the nearest point is in the direction of the radius from the center.
        return place.x < place.y;
    }

    // The nearest point of the corner's curve decides. One step towards it from the middle of the curve is enough: around the center of the
    // circle that has the same bend there. The point is divided by the radii.
    precise vec2 center = (radius.x * radius.x - radius.y * radius.y) * vec2(0.35355339, -0.35355339) / radius, way = max(place, 0) - center;
    precise vec2 diagonal = radius * 0.70710678 - center;
    precise float reach = sqrt(diagonal.x * diagonal.x + diagonal.y * diagonal.y);
    precise float distance = sqrt(way.x * way.x + way.y * way.y);
    precise vec2 nearest = max((way * reach / max(distance, 1e-6) + center) / radius, 0);
    precise vec2 scaled = nearest * radius.yx;
    return scaled.x < scaled.y;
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
    precise vec2 first = position - halfSize, last = position + halfSize;
    precise float fullRow = GetNormal(first.x, last.x);
    precise float result = fullRow * GetNormal(first.y + bottom, last.y - top);
    if (top > 0)
    {
        result += GetShadowOfCorners(position.x, -last.y + top, halfSize.x, vec4(radiusX.xy, radiusY.xy), top, fullRow);
    }
    if (bottom > 0)
    {
        result += GetShadowOfCorners(position.x, first.y + bottom, halfSize.x, vec4(radiusX.wz, radiusY.wz), bottom, fullRow);
    }

    // A frame ends the shadow at 3 standard deviations, and what is left there would be an edge. So the ends of the curve become 0 and 1.
    result = clamp((result - 0.00158) * (1.0 / (1 - 2 * 0.00158)), 0, 1);
    return result;
}
