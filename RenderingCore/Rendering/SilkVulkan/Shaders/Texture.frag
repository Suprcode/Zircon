#version 450
layout(set = 0, binding = 0) uniform sampler2D uTexture;
layout(push_constant) uniform PushConstants
{
    vec2 uViewport;
    vec4 uTint;
    vec4 uSource;
    vec4 uOutlineColour;
    vec4 uEffect;
} pushConstants;
layout(location = 0) in vec2 vTexCoord;
layout(location = 1) in vec4 vColour;
layout(location = 2) in vec2 vScreenPos;
layout(location = 3) flat in vec4 vSource;
layout(location = 0) out vec4 outColour;

bool InsideSource(vec2 uv)
{
    vec2 sourceMin = min(pushConstants.uSource.xy, pushConstants.uSource.zw);
    vec2 sourceMax = max(pushConstants.uSource.xy, pushConstants.uSource.zw);
    return uv.x >= sourceMin.x && uv.x <= sourceMax.x &&
           uv.y >= sourceMin.y && uv.y <= sourceMax.y;
}

vec4 SampleSprite(vec2 uv)
{
    if (!InsideSource(uv))
        return vec4(0.0);

    return texture(uTexture, uv);
}

bool IsDarkShadow(vec4 texel)
{
    return texel.a >= 0.75 && max(max(texel.r, texel.g), texel.b) <= 0.55;
}

bool IsSimilar(vec4 first, vec4 second)
{
    return length(first.rgb - second.rgb) <= 0.20;
}

bool IsTransparent(vec4 texel)
{
    return texel.a <= 0.25;
}

vec4 LoadSourcePixel(ivec2 pixel, ivec2 sourceMin, ivec2 sourceMax)
{
    if (pixel.x < sourceMin.x || pixel.y < sourceMin.y || pixel.x > sourceMax.x || pixel.y > sourceMax.y)
        return vec4(0.0);

    return texelFetch(uTexture, pixel, 0);
}

bool IsSimilarShadow(vec4 candidate, vec4 reference)
{
    return IsDarkShadow(candidate) && IsSimilar(candidate, reference);
}

int ShadowSupport(vec4 candidate, vec4 reference)
{
    return IsSimilarShadow(candidate, reference) ? 1 : 0;
}

vec4 MakeShadowPixel(vec4 shadow, float coverage, float shadowOpacity)
{
    float opacity = clamp(coverage, 0.0, 1.0) * shadowOpacity;
    vec3 colour = pushConstants.uTint.x > 0.5 ? shadow.rgb : shadow.rgb * opacity;
    return vec4(colour, shadow.a * opacity);
}

vec4 FillShadowHatch(vec2 uv)
{
    float shadowOpacity = clamp(pushConstants.uEffect.y, 0.0, 1.0);
    vec4 center = texture(uTexture, uv);
    bool centerTransparent = IsTransparent(center);
    if (!centerTransparent && !IsDarkShadow(center))
        return center;

    ivec2 textureSize = max(ivec2(pushConstants.uEffect.zw), ivec2(1));
    vec2 sourceUvMin = min(vSource.xy, vSource.zw);
    vec2 sourceUvMax = max(vSource.xy, vSource.zw);
    ivec2 sourceMin = clamp(ivec2(round(sourceUvMin * vec2(textureSize))), ivec2(0), textureSize - 1);
    ivec2 sourceMax = clamp(ivec2(round(sourceUvMax * vec2(textureSize))) - 1, sourceMin, textureSize - 1);
    ivec2 pixel = clamp(ivec2(floor(uv * vec2(textureSize))), sourceMin, sourceMax);

    if (centerTransparent)
    {
        vec4 left = LoadSourcePixel(pixel + ivec2(-1, 0), sourceMin, sourceMax);
        vec4 right = LoadSourcePixel(pixel + ivec2(1, 0), sourceMin, sourceMax);
        vec4 up = LoadSourcePixel(pixel + ivec2(0, -1), sourceMin, sourceMax);
        vec4 down = LoadSourcePixel(pixel + ivec2(0, 1), sourceMin, sourceMax);

        vec4 reference = IsDarkShadow(left) ? left :
                         IsDarkShadow(right) ? right :
                         IsDarkShadow(up) ? up : down;
        if (!IsDarkShadow(reference))
            return center;

        bool shadowLeft = IsSimilarShadow(left, reference);
        bool shadowRight = IsSimilarShadow(right, reference);
        bool shadowUp = IsSimilarShadow(up, reference);
        bool shadowDown = IsSimilarShadow(down, reference);
        int support = (shadowLeft ? 1 : 0) + (shadowRight ? 1 : 0) +
                      (shadowUp ? 1 : 0) + (shadowDown ? 1 : 0);
        bool touchesArtwork =
            (!IsTransparent(left) && !shadowLeft) ||
            (!IsTransparent(right) && !shadowRight) ||
            (!IsTransparent(up) && !shadowUp) ||
            (!IsTransparent(down) && !shadowDown);

        if (support < 2)
        {
            if (support == 1 && touchesArtwork)
                return MakeShadowPixel(reference, 1.0, shadowOpacity);

            return center;
        }

        vec4 shadow = ((shadowLeft ? left : vec4(0.0)) + (shadowRight ? right : vec4(0.0)) +
                       (shadowUp ? up : vec4(0.0)) + (shadowDown ? down : vec4(0.0))) / float(support);

        if (touchesArtwork)
            return MakeShadowPixel(shadow, 1.0, shadowOpacity);

        int shapeSupport = support;
        shapeSupport += pixel.x == sourceMin.x ? 1 : 0;
        shapeSupport += pixel.x == sourceMax.x ? 1 : 0;
        shapeSupport += pixel.y == sourceMin.y ? 1 : 0;
        shapeSupport += pixel.y == sourceMax.y ? 1 : 0;
        return MakeShadowPixel(shadow, float(min(shapeSupport, 4)) * 0.25, shadowOpacity);
    }

    vec4 left = LoadSourcePixel(pixel + ivec2(-1, 0), sourceMin, sourceMax);
    vec4 right = LoadSourcePixel(pixel + ivec2(1, 0), sourceMin, sourceMax);
    vec4 up = LoadSourcePixel(pixel + ivec2(0, -1), sourceMin, sourceMax);
    vec4 down = LoadSourcePixel(pixel + ivec2(0, 1), sourceMin, sourceMax);

    bool leftTransparent = IsTransparent(left);
    bool rightTransparent = IsTransparent(right);
    bool upTransparent = IsTransparent(up);
    bool downTransparent = IsTransparent(down);
    bool allTransparent = leftTransparent && rightTransparent && upTransparent && downTransparent;

    bool touchesArtwork =
        (!leftTransparent && !IsSimilarShadow(left, center)) ||
        (!rightTransparent && !IsSimilarShadow(right, center)) ||
        (!upTransparent && !IsSimilarShadow(up, center)) ||
        (!downTransparent && !IsSimilarShadow(down, center));

    if (!allTransparent && !touchesArtwork)
        return center;

    vec4 topLeft = LoadSourcePixel(pixel + ivec2(-1, -1), sourceMin, sourceMax);
    vec4 topRight = LoadSourcePixel(pixel + ivec2(1, -1), sourceMin, sourceMax);
    vec4 bottomLeft = LoadSourcePixel(pixel + ivec2(-1, 1), sourceMin, sourceMax);
    vec4 bottomRight = LoadSourcePixel(pixel + ivec2(1, 1), sourceMin, sourceMax);

    int diagonalSupport = 0;
    diagonalSupport += ShadowSupport(topLeft, center);
    diagonalSupport += ShadowSupport(topRight, center);
    diagonalSupport += ShadowSupport(bottomLeft, center);
    diagonalSupport += ShadowSupport(bottomRight, center);

    if (!allTransparent)
    {
        int transparentSupport = (leftTransparent ? 1 : 0) + (rightTransparent ? 1 : 0) +
                                 (upTransparent ? 1 : 0) + (downTransparent ? 1 : 0);

        if (touchesArtwork && transparentSupport >= 2 && diagonalSupport > 0)
            return MakeShadowPixel(center, 1.0, shadowOpacity);

        return center;
    }

    if (diagonalSupport > 0)
    {
        diagonalSupport += pixel.x == sourceMin.x || pixel.y == sourceMin.y ? 1 : 0;
        diagonalSupport += pixel.x == sourceMax.x || pixel.y == sourceMin.y ? 1 : 0;
        diagonalSupport += pixel.x == sourceMin.x || pixel.y == sourceMax.y ? 1 : 0;
        diagonalSupport += pixel.x == sourceMax.x || pixel.y == sourceMax.y ? 1 : 0;
        diagonalSupport = min(diagonalSupport, 4);
    }

    if (diagonalSupport >= 2)
    {
        return MakeShadowPixel(center, (1.0 + float(diagonalSupport)) * 0.2, shadowOpacity);
    }
    else
    {
        int support = 0;
        support += ShadowSupport(LoadSourcePixel(pixel + ivec2(-2, 0), sourceMin, sourceMax), center);
        support += ShadowSupport(LoadSourcePixel(pixel + ivec2(2, 0), sourceMin, sourceMax), center);
        support += ShadowSupport(LoadSourcePixel(pixel + ivec2(0, -2), sourceMin, sourceMax), center);
        support += ShadowSupport(LoadSourcePixel(pixel + ivec2(0, 2), sourceMin, sourceMax), center);
        support += ShadowSupport(LoadSourcePixel(pixel + ivec2(-2, -2), sourceMin, sourceMax), center);
        support += ShadowSupport(LoadSourcePixel(pixel + ivec2(2, -2), sourceMin, sourceMax), center);
        support += ShadowSupport(LoadSourcePixel(pixel + ivec2(-2, 2), sourceMin, sourceMax), center);
        support += ShadowSupport(LoadSourcePixel(pixel + ivec2(2, 2), sourceMin, sourceMax), center);

        float coverage = max(0.25, (1.0 + float(support)) / 9.0);
        return MakeShadowPixel(center, coverage, shadowOpacity);
    }
}

// Interpolate premultiplied texels. Clamp at the map boundary, including
// the half-texel margin around the first and last source pixel centres.
vec4 UpscaleTexture(vec2 uv, vec2 size, float mode, vec4 bounds, bool straightAlpha)
{
    // Keep every tap within this sprite, even on a shared atlas page.
    vec2 lower = max(round(bounds.xy * size), vec2(0.0, 0.0));
    vec2 upper = min(round(bounds.zw * size), size) - 1.0;
    vec2 p = clamp(uv * size - 0.5, lower, upper);
    ivec2 lo = ivec2(p);
    ivec2 hi = min(lo + 1, ivec2(upper));
    vec2 t = fract(p);
    vec4 a = texelFetch(uTexture, ivec2(lo), 0);
    vec4 b = texelFetch(uTexture, ivec2(hi.x, lo.y), 0);
    vec4 c = texelFetch(uTexture, ivec2(lo.x, hi.y), 0);
    vec4 d = texelFetch(uTexture, ivec2(hi), 0);

    if (straightAlpha)
    {
        a.rgb *= a.a;
        b.rgb *= b.a;
        c.rgb *= c.a;
        d.rgb *= d.a;
    }

    // Narrow the transition without ringing or overshooting local colours.
    if (mode >= 2.0)
        t = mix(t, t * t * (3.0 - 2.0 * t), 0.75);
    vec4 baseColour = mix(mix(a, b, t.x), mix(c, d, t.x), t.y);
    if (mode < 3.0)
        return baseColour;

    // Prefer the triangle split along the more consistent diagonal.
    // Fade to the separable filter on low contrast or ambiguous detail.
    float ad = dot(a - d, a - d);
    float bc = dot(b - c, b - c);
    float confidence = abs(ad - bc) / (ad + bc + 0.015);
    float alongAD = min(t.x, t.y) - t.x * t.y;
    float alongBC = max(t.x + t.y - 1.0, 0.0) - t.x * t.y;
    return baseColour + (a + d - b - c) * (ad < bc ? alongAD : alongBC) * confidence;
}

void main()
{
    int effectMode = int(pushConstants.uEffect.x + 0.5);

    if (effectMode == 2)
    {
        vec4 center = SampleSprite(vTexCoord);
        if (center.a > 0.01)
            discard;

        vec2 textureSize = max(pushConstants.uEffect.zw, vec2(1.0));
        float thickness = max(pushConstants.uEffect.y, 1.0);
        vec2 texel = 1.0 / textureSize;
        bool hasNeighbour = false;
        float minNeighbourDistance = thickness + 1.0;
        int radius = int(ceil(thickness));

        for (int y = -radius; y <= radius; y++)
        {
            for (int x = -radius; x <= radius; x++)
            {
                if (x == 0 && y == 0)
                    continue;

                vec2 offset = vec2(float(x), float(y));
                if (SampleSprite(vTexCoord + offset * texel).a > 0.05)
                {
                    hasNeighbour = true;
                    minNeighbourDistance = min(minNeighbourDistance, length(offset));
                }
            }
        }

        if (!hasNeighbour)
            discard;

        float falloff = thickness <= 1.0 ? 0.0 : clamp((minNeighbourDistance - 1.0) / max(1.0, thickness - 1.0), 0.0, 1.0);
        float outlineAlpha = mix(1.0, 0.5, falloff) * pushConstants.uOutlineColour.a * vColour.a;
        outColour = vec4(pushConstants.uOutlineColour.rgb * outlineAlpha, outlineAlpha);
        return;
    }

    if (effectMode == 3)
    {
        vec4 bounds = pushConstants.uSource;
        vec2 boundsMin = min(bounds.xy, bounds.zw);
        vec2 boundsMax = max(bounds.xy, bounds.zw);

        float distLeft = boundsMin.x - vScreenPos.x;
        float distTop = boundsMin.y - vScreenPos.y;
        float distRight = vScreenPos.x - boundsMax.x;
        float distBottom = vScreenPos.y - boundsMax.y;
        float shadowDistance = max(max(distLeft, distTop), max(distRight, distBottom));

        // Keep the boundary covered: at fractional scales it can lie on a pixel
        // centre excluded by the image's bottom/right rasterization edges. Allow
        // a tiny overlap (in screen pixels) for interpolation roundoff as well.
        vec2 pixelSize = fwidth(vScreenPos);
        float edgeTolerance = 0.001 * max(pixelSize.x, pixelSize.y);
        if (shadowDistance < -edgeTolerance)
            discard;

        float shadowSize = max(pushConstants.uEffect.y, 0.0001);
        float maxAlpha = pushConstants.uEffect.z;
        float alpha = clamp(1.0 - max(shadowDistance, 0.0) / shadowSize, 0.0, 1.0) * maxAlpha * pushConstants.uOutlineColour.a * vColour.a;

        outColour = vec4(pushConstants.uOutlineColour.rgb * alpha, alpha);
        return;
    }

    if (effectMode == 7)
    {
        vec4 ui = UpscaleTexture(vTexCoord, pushConstants.uEffect.zw, pushConstants.uEffect.y,
                                 vSource, pushConstants.uTint.x > 0.5);
        outColour = vec4(ui.rgb * vColour.rgb * vColour.a, ui.a * vColour.a);
        return;
    }

    vec4 texel;
    if (effectMode == 5 && pushConstants.uEffect.y > 0.0)
        texel = UpscaleTexture(vTexCoord, pushConstants.uEffect.zw, pushConstants.uEffect.y, vec4(0, 0, 1, 1), false);
    else
        texel = effectMode == 4 ? FillShadowHatch(vTexCoord) : texture(uTexture, vTexCoord);
    float sourceAlpha = pushConstants.uTint.x > 0.5 ? texel.a : 1.0;

    if (effectMode == 5)
    {
        float alpha = texel.a * vColour.a;
        vec3 colour = texel.a > 0.0001 ? texel.rgb / texel.a : vec3(0.0);

        colour *= exp2(pushConstants.uSource.x);
        colour = (colour - 0.5) * pushConstants.uSource.y + 0.5;

        float luminance = dot(colour, vec3(0.2126, 0.7152, 0.0722));
        // Reduce near-black colour banding without reducing shadow luminance.
        float saturation = pushConstants.uSource.z;
        if (pushConstants.uSource.y > 1.0)
            saturation *= smoothstep(0.0, 10.0 / 255.0, luminance);
        colour = mix(vec3(luminance), colour, saturation);

        vec3 tint = mix(vec3(1.0), pushConstants.uOutlineColour.rgb, pushConstants.uSource.w);
        colour = clamp(colour * tint, 0.0, 1.0);

        outColour = vec4(colour * vColour.rgb * alpha, alpha);
        return;
    }

    if (effectMode == 1)
    {
        float gray = dot(texel.rgb, vec3(0.299, 0.587, 0.114));
        outColour = vec4(vec3(gray) * vColour.rgb * vColour.a * sourceAlpha,
                         texel.a * vColour.a);
        return;
    }

    outColour = vec4(texel.rgb * vColour.rgb * vColour.a * sourceAlpha,
                     texel.a * vColour.a);
}
