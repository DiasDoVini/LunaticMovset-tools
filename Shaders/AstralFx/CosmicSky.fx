// The cosmic sky: a window onto a drifting night sky, a violet nebula with magenta and teal
// clouds and twinkling stars, with gold trim that shimmers with a travelling glint.
//
// RobePass paints only the pixels a sprite marks (see below), so a robe keeps its mask, its
// outline and its shading; FillPass paints a whole sprite. Both work as an armor shader (a
// dye, or DrawData.shader) and as a pass applied by hand.
//
// The sprite marks what to paint: robe pixels are pure blue and trim pixels pure green,
// each channel holding the shade (so the folds keep their light and shadow). Everything
// else (the mask, the outline) is drawn as it is.
//
// FillPass paints a whole sprite with the same sky: its brightness becomes the shade and
// its brightest parts burn white like the core of a star.
// uShaderSpecificData.x and .z set how many texture pixels, across and down, make one pixel
// of sky (1 when 0; .z follows .x when 0), so stretched sprites keep square sky pixels.
// uShaderSpecificData.y at 1 takes the shade from the alpha instead, for soft white glows
// whose falloff is all in the alpha (a beam or aura then burns white down its middle).

sampler uImage0 : register(s0);

float3 uColor;
float3 uSecondaryColor;
float uOpacity;
float uSaturation;
float uRotation;
float uTime;
float4 uSourceRect;
float2 uWorldPosition;
float uDirection;
float3 uLightSource;
float2 uImageSize0;
float4 uShaderSpecificData;

float Hash(float2 p)
{
    return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
}

float Noise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = Hash(i);
    float b = Hash(i + float2(1.0, 0.0));
    float c = Hash(i + float2(0.0, 1.0));
    float d = Hash(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float Fbm(float2 p)
{
    return Noise(p) * 0.55 + Noise(p * 2.03 + 17.0) * 0.3 + Noise(p * 4.1 + 41.0) * 0.15;
}

float3 Cosmos(float2 pixel, float shade)
{
    float t = uTime;
    float2 p = pixel / 13.0 + float2(t * 0.06, t * 0.025);

    float body = Fbm(p);
    float3 color = lerp(float3(0.03, 0.02, 0.11), float3(0.26, 0.07, 0.46), body);

    float magenta = smoothstep(0.55, 0.82, Fbm(p * 1.6 + float2(5.0, -t * 0.05)));
    float teal = smoothstep(0.6, 0.86, Fbm(p * 0.8 + float2(11.0, t * 0.04)));
    color += float3(0.85, 0.16, 0.62) * magenta * 0.75;
    color += float3(0.10, 0.72, 0.85) * teal * 0.55;

    // The folds of the robe still read: dark creases, lit ridges.
    color *= 0.45 + 0.85 * shade;

    // Stars, one per lucky pixel, each twinkling at its own pace; a few drift through.
    float lucky = Hash(pixel);
    float twinkle = 0.5 + 0.5 * sin(t * 3.0 + lucky * 60.0);
    color += float3(1.0, 0.94, 1.0) * step(0.975, lucky) * twinkle;

    float2 drifting = floor(pixel + float2(floor(t * 4.0), 0.0));
    color += float3(0.8, 0.9, 1.0) * step(0.993, Hash(drifting + 3.7)) * 0.8;

    return color;
}

float3 Trim(float2 pixel, float shade)
{
    float3 gold = lerp(float3(0.55, 0.38, 0.10), float3(1.0, 0.9, 0.55), shade);

    // A glint that sweeps diagonally across the trim every couple of seconds.
    float sweep = frac((pixel.x + pixel.y) * 0.025 - uTime * 0.45);
    float glint = smoothstep(0.9, 1.0, sweep);
    return gold + float3(1.0, 0.95, 0.8) * glint * 0.8;
}

float4 RobePass(float4 sampleColor : COLOR0, float2 coords : TEXCOORD0) : COLOR0
{
    float4 texel = tex2D(uImage0, coords);

    if (texel.a < 0.01)
    {
        return texel * sampleColor;
    }

    float3 rgb = texel.rgb / texel.a;
    float2 pixel = floor(coords * uImageSize0 - uSourceRect.xy);

    if (rgb.r < 0.01 && rgb.g < 0.01 && rgb.b > 0.05)
    {
        rgb = Cosmos(pixel, rgb.b);
    }
    else if (rgb.r < 0.01 && rgb.b < 0.01 && rgb.g > 0.05)
    {
        rgb = Trim(pixel, rgb.g);
    }

    return float4(rgb * texel.a, texel.a) * sampleColor;
}

float4 FillPass(float4 sampleColor : COLOR0, float2 coords : TEXCOORD0) : COLOR0
{
    float4 texel = tex2D(uImage0, coords);

    if (texel.a < 0.01)
    {
        return float4(0.0, 0.0, 0.0, 0.0);
    }

    float3 rgb = texel.rgb / texel.a;
    float shade = lerp(dot(rgb, float3(0.3, 0.59, 0.11)), texel.a, uShaderSpecificData.y);
    float grainX = uShaderSpecificData.x > 0.0 ? uShaderSpecificData.x : 1.0;
    float grainY = uShaderSpecificData.z > 0.0 ? uShaderSpecificData.z : grainX;
    float2 pixel = floor((coords * uImageSize0 - uSourceRect.xy) / float2(grainX, grainY));
    float3 sky = Cosmos(pixel, shade);
    sky = lerp(sky, float3(1.0, 0.97, 1.0), smoothstep(0.78, 1.0, shade));
    return float4(sky * texel.a, texel.a) * sampleColor;
}

technique Technique1
{
    pass RobePass
    {
        PixelShader = compile ps_3_0 RobePass();
    }

    pass FillPass
    {
        PixelShader = compile ps_3_0 FillPass();
    }
}
