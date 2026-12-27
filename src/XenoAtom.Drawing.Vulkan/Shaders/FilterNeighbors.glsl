// The operations of a FilterProgram that read the neighbors of a pixel, or compute a noise. The formulas are the ones of FilterKernels.Neighbors.cs. The files
// with HAS_NEIGHBORS have a pipeline of their own, so all other programs stay as fast as they are.
const uint OperationLargest = 15;
const uint OperationSmallest = 16;
const uint OperationKernel = 17;
const uint OperationLight = 18;
const uint OperationDisplace = 19;
const uint OperationNoise = 20;

// The kinds of LightSourceKind.
const uint LightDistant = 0;
const uint LightSpot = 2;

// The softness of the edge of a cone, as in browsers: the cosine of the angle changes by so much.
const float EdgeOfCone = 0.016;

const uint CellCount = 256;

// Takes the alpha out of a color, and keeps it as the fourth number. Below one step of 8 bits, the color counts in proportion: here it changes other pixels, and of
// one that nobody can see, it is hardly more than a rounding.
vec4 GetVisibleLight(vec4 color) { return vec4(color.rgb / max(color.a, 1 / 255.0), color.a); }

// A pixel of the first or of the second picture. There can be none: then all is transparent, and a table of factors can still give a color.
vec4 ReadNeighbor(uint picture, Filter layer, vec2 place) { return picture > 1 ? vec4(0) : ReadPixelOfPicture(picture == 1, layer, place); }

// The largest or the smallest numbers of some pixels in a row or in a column.
vec4 GetWindow(uint picture, Filter layer, vec2 place, vec4 window, bool isLargest)
{
    vec2 direction = (uint(window.w) & 1) != 0 ? vec2(0, 1) : vec2(1, 0);
    float next = window.x;
    vec4 color = ReadNeighbor(picture, layer, place + direction * next);
    while (next < window.y)
    {
        next = min(next + window.z, window.y);
        vec4 other = ReadNeighbor(picture, layer, place + direction * next);
        color = isLargest ? max(color, other) : min(color, other);
    }
    return color;
}

vec4 ApplyKernel(uint picture, Filter layer, vec2 place, uint first)
{
    vec4 size = Stops[first].Color, start = Stops[first + 1].Color;
    bool preservesAlpha = size.w != 0;
    int columns = int(size.y), count = columns * int(size.z);
    vec4 color = vec4(0);
    for (int i = 0; i < count; i++)
    {
        vec4 pixel = ReadNeighbor(picture, layer, place + start.xy + vec2(i % columns, i / columns));
        color += (preservesAlpha ? GetVisibleLight(pixel) : pixel) * Stops[first + 2 + i / 4].Color[i % 4];
    }
    if (preservesAlpha)
    {
        float alpha = ReadNeighbor(picture, layer, place).a;
        return vec4(clamp(color.rgb + start.z * alpha, 0, 1), 1) * alpha;
    }
    color.a += start.z; // Not cut yet
    return CutColor(vec4(color.rgb + start.z * color.a, color.a));
}

// The largest number becomes 1 first, or the squares of large ones would be infinite. Without a length, there is no direction.
vec3 GetDirection(vec3 way)
{
    vec3 size = abs(way);
    way /= max(max(size.x, size.y), max(size.z, MinAlpha));
    return way / max(sqrt(dot(way, way)), MinAlpha);
}

// Below, a number can be denormal.
float PowOrZero(float value, float power) { return value > MinAlpha ? pow(value, power) : 0; }

vec4 ApplyLight(uint picture, Filter layer, vec2 place, uint first)
{
    vec4 area = Stops[first].Color, toLayer = Stops[first + 1].Color, start = Stops[first + 2].Color, slopes = Stops[first + 3].Color;
    vec4 position = Stops[first + 4].Color, axis = Stops[first + 5].Color, color = Stops[first + 6].Color, strengths = Stops[first + 7].Color;

    // Beside an edge of the area, the pixel itself stands for the one beyond it, and counts less. Pixels beyond the area know nothing of it.
    bool isInside = all(greaterThan(Place, area.xy)) && all(lessThan(Place, area.zw));
    vec2 hasFirst = isInside ? vec2(greaterThan(Place - 1, area.xy)) : vec2(1), hasLast = isInside ? vec2(lessThan(Place + 1, area.zw)) : vec2(1);
    float heights[9];
    for (int i = 0; i < 9; i++)
    {
        heights[i] = ReadNeighbor(picture, layer, place + clamp(vec2(i % 3 - 1, i / 3 - 1), -hasFirst, hasLast)).a;
    }
    vec3 weightsX = vec3(hasFirst.y, 2, hasLast.y), weightsY = vec3(hasFirst.x, 2, hasLast.x);
    vec2 slope = 2 * vec2(dot(weightsX, vec3(heights[2] - heights[0], heights[5] - heights[3], heights[8] - heights[6])),
        dot(weightsY, vec3(heights[6] - heights[0], heights[7] - heights[1], heights[8] - heights[2])))
        / (vec2(dot(weightsX, vec3(1)), dot(weightsY, vec3(1))) * max(hasFirst + hasLast, vec2(1)));
    vec3 normal = GetDirection(vec3(-(slope.x * slopes.xz + slope.y * slopes.yw), 1));

    vec3 toLight = position.xyz;
    if (uint(position.w) != LightDistant)
    {
        vec2 way = Place - 0.5 - start.xy;
        toLight = GetDirection(position.xyz - vec3(way.x * toLayer.xy + way.y * toLayer.zw, heights[4] * color.w));
    }
    float light = strengths.x;
    if (uint(position.w) == LightSpot)
    {
        float cosine = -dot(toLight, axis.xyz);
        light *= PowOrZero(cosine, strengths.y) * clamp((cosine - axis.w) / EdgeOfCone, 0, 1);
    }
    bool isDiffuse = strengths.z < 0;
    light *= isDiffuse ? dot(normal, toLight) : PowOrZero(dot(normal, GetDirection(toLight + vec3(0, 0, 1))), strengths.z);
    vec3 result = clamp(light * color.rgb, 0, 1);
    return vec4(result, isDiffuse ? 1 : max(max(result.r, result.g), result.b));
}

// The color between the four pixels at the place that a color of the map gives.
vec4 Displace(uint picture, Filter layer, vec2 place, vec4 color, uint first)
{
    vec4 matrix = Stops[first].Color, channels = Stops[first + 1].Color;
    color = GetVisibleLight(color);
    vec2 way = clamp(vec2(color[uint(channels.z)], color[uint(channels.w)]), 0, 1) - 0.5;
    way = RoundPlace(way.x * matrix.xy + way.y * matrix.zw);
    vec2 whole = floor(way), share = way - whole;
    place += whole;
    return MixColors(
        MixColors(ReadNeighbor(picture, layer, place), ReadNeighbor(picture, layer, place + vec2(1, 0)), share.x),
        MixColors(ReadNeighbor(picture, layer, place + vec2(0, 1)), ReadNeighbor(picture, layer, place + vec2(1, 1)), share.x), share.y);
}

uint GetHash(uint table, uint index)
{
    index &= CellCount - 1;
    return uint(Stops[table + index / 4].Color[index % 4]);
}

// Of a noise that repeats, a cell behind the last one is one at the beginning. Without this, both numbers are 0.
uint GetCell(float cell, float start, float count) { return uint(int(cell >= 0 ? cell - count + start : cell + start)); }

vec4 GetHeight(uint table, uint index, vec2 way)
{
    uint slope = table + CellCount / 4 + 2 * GetHash(table, index);
    return way.x * Stops[slope].Color + way.y * Stops[slope + 1].Color;
}

vec4 GetNoise(uint first)
{
    uint octaves = uint(Stops[first].Color.y), table = first + 2 + 3 * octaves;
    bool isFractal = Stops[first].Color.z != 0;
    vec2 way = Place - 0.5 - Stops[first + 1].Color.xy;
    vec4 color = vec4(0);
    float strength = 1;
    for (uint octave = 0; octave < octaves; octave++)
    {
        uint item = first + 2 + 3 * octave;
        vec4 steps = Stops[item].Color, start = Stops[item + 1].Color, wrap = Stops[item + 2].Color;
        vec2 place = start.xy + way.x * steps.xy + way.y * steps.zw, cell = floor(place), near = place - cell, far = near - 1, share = near * near * (3 - 2 * near);
        cell += start.zw;
        uint left = GetHash(table, GetCell(cell.x, wrap.x, wrap.z)), right = GetHash(table, GetCell(cell.x + 1, wrap.x, wrap.z));
        uint top = GetCell(cell.y, wrap.y, wrap.w), bottom = GetCell(cell.y + 1, wrap.y, wrap.w);
        vec4 noise = MixColors(
            MixColors(GetHeight(table, left + top, near), GetHeight(table, right + top, vec2(far.x, near.y)), share.x),
            MixColors(GetHeight(table, left + bottom, vec2(near.x, far.y)), GetHeight(table, right + bottom, far), share.x), share.y);
        color += (isFractal ? noise : abs(noise)) * strength;
        strength /= 2;
    }
    color = clamp(isFractal ? (color + 1) / 2 : color, 0, 1);
    return vec4(color.rgb, 1) * color.a;
}

// The color of the operation in an item. The last one of its items is the next one then.
vec4 ReadNeighbors(uint index, inout uint i)
{
    uint operation = uint(Stops[i].Offset), first = i;
    vec4 numbers = Stops[i].Color;
    uint picture;
    switch (operation)
    {
        case OperationKernel:
            picture = uint(Stops[i + 1].Color.w);
            i += uint(numbers.x) - 1;
            break;
        case OperationLight:
            picture = uint(Stops[i + 7].Color.w);
            i += 7;
            break;
        case OperationDisplace:
            picture = uint(Stops[i + 1].Color.x);
            i++;
            break;
        case OperationNoise:
            i += uint(numbers.x) - 1;
            return GetNoise(first);
        default:
            picture = uint(numbers.w) / 2;
            break;
    }

    Filter layer = Filters[index + uint(picture == 1)];
    vec2 place = Place + layer.Offset;
    switch (operation)
    {
        case OperationKernel: return ApplyKernel(picture, layer, place, first);
        case OperationLight: return ApplyLight(picture, layer, place, first);
        case OperationDisplace:
            uint map = uint(Stops[first + 1].Color.y);
            Filter layerOfMap = Filters[index + uint(map == 1)];
            return Displace(picture, layer, place, ReadNeighbor(map, layerOfMap, Place + layerOfMap.Offset), first);
        default: return GetWindow(picture, layer, place, numbers, operation == OperationLargest);
    }
}
