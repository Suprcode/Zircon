cbuffer EffectBuffer : register(b1)
{
    float4 GradeSettings;
    float4 GradeTint;
    float4 Effect;
    float4 Padding;
};

struct PS_INPUT
{
    float4 Pos : SV_POSITION;
    float2 Tex : TEXCOORD0;
    float4 Col : COLOR0;
    float TexIndex : TEXCOORD1;
    float2 ScreenPos : TEXCOORD2;
    nointerpolation float4 Source : TEXCOORD3;
};

Texture2D shaderTexture : register(t0);
SamplerState sampleState : register(s0);

// Interpolate premultiplied texels. Clamp at the map boundary, including
// the half-texel margin around the first and last source pixel centres.
float4 UpscaleTexture(float2 uv, float2 size, float mode, float4 bounds, bool straightAlpha)
{
    // Keep every tap within this sprite, even on a shared atlas page.
    float2 lower = max(round(bounds.xy * size), float2(0.0, 0.0));
    float2 upper = min(round(bounds.zw * size), size) - 1.0;
    float2 p = clamp(uv * size - 0.5, lower, upper);
    int2 lo = int2(p);
    int2 hi = min(lo + 1, int2(upper));
    float2 t = frac(p);
    float4 a = shaderTexture.Load(int3(lo, 0));
    float4 b = shaderTexture.Load(int3(hi.x, lo.y, 0));
    float4 c = shaderTexture.Load(int3(lo.x, hi.y, 0));
    float4 d = shaderTexture.Load(int3(hi, 0));

    if (straightAlpha)
    {
        a.rgb *= a.a;
        b.rgb *= b.a;
        c.rgb *= c.a;
        d.rgb *= d.a;
    }

    // Narrow the transition without ringing or overshooting local colours.
    if (mode >= 2.0)
        t = lerp(t, t * t * (3.0 - 2.0 * t), 0.75);
    float4 baseColour = lerp(lerp(a, b, t.x), lerp(c, d, t.x), t.y);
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

float4 PS_COLOUR_GRADE(PS_INPUT input) : SV_Target
{
    if (Effect.x == 7.0)
    {
        float4 ui = UpscaleTexture(input.Tex, Effect.zw, Effect.y, input.Source, true);
        return float4(ui.rgb * input.Col.rgb * input.Col.a, ui.a * input.Col.a);
    }

    float4 texel = Effect.y > 0.0
        ? UpscaleTexture(input.Tex, Effect.zw, Effect.y, float4(0, 0, 1, 1), false)
        : shaderTexture.SampleLevel(sampleState, input.Tex, 0);
    float alpha = texel.a * input.Col.a;
    float3 colour = texel.a > 0.0001 ? texel.rgb / texel.a : 0.0;

    colour *= exp2(GradeSettings.x);
    float luminance = dot(colour, float3(0.2126, 0.7152, 0.0722));
    colour = lerp(luminance.xxx, colour, GradeSettings.z);

    // Two quadratic arcs fix black, mid-grey and white with slope Contrast at mid-grey.
    // Factor out luminance so all channels share the gain, even at black.
    float y = saturate(luminance);
    float gain = 1.0 + (GradeSettings.y - 1.0) * (2.0 * y - 1.0) * (1.0 - y) / max(y, 1.0 - y);
    float3 tint = lerp(1.0.xxx, GradeTint.rgb, GradeSettings.w);
    colour = saturate(colour * gain * tint);

    return float4(colour * input.Col.rgb * alpha, alpha);
}
