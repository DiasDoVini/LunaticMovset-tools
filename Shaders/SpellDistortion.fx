// Screen filter shared by every spell that warps space. Each spell registers up to
// MAX_SOURCES sources per tick through SpellDistortionSystem; this pass adds up their
// displacements and samples the screen once.
//
// Per source:
//   uSourcePos[i]    xy centre in world pixels, z radius in world pixels, w strength
//   uSourceShape[i]  x kind, y progress (0..1), z angle (radians), w length (world pixels)
//   uSourceTint[i]   rgb glow colour, a glow amount
//
// Kinds: 0 shockwave ring, 1 pinch, 2 bulge, 3 swirl, 4 ripple, 5 heat haze, 6 beam.
// For the beam, z radius is the half-width and the beam runs from the centre along the angle.
// Strength is in world pixels for shockwave, ripple, heat and beam, a fraction of the
// offset for pinch and bulge, and radians for swirl.

#define MAX_SOURCES 8

sampler uImage0 : register(s0);

float uOpacity;
float uTime;
float uIntensity;
float uProgress;

// uColor.r drains the colour from the screen: the null cultist's borrowed magic turns the
// world grey while it is cast.
float3 uColor;
float2 uScreenResolution;
float2 uScreenPosition;
float2 uZoom;

float uSourceCount;
float4 uSourcePos[MAX_SOURCES];
float4 uSourceShape[MAX_SOURCES];
float4 uSourceTint[MAX_SOURCES];

float2 Rotate(float2 v, float angle)
{
    float s = sin(angle);
    float c = cos(angle);
    return float2(v.x * c - v.y * s, v.x * s + v.y * c);
}

float4 DistortPass(float2 coords : TEXCOORD0) : COLOR0
{
    float2 pixel = coords * uScreenResolution;
    float zoom = uZoom.x;
    float2 displacement = float2(0, 0);
    float3 glow = float3(0, 0, 0);

    [loop] for (int i = 0; i < MAX_SOURCES; i++)
    {
        if (i >= uSourceCount)
        {
            break;
        }

        // The screen is zoomed around its middle, so map world positions the same way.
        float2 centre = (uSourcePos[i].xy - uScreenPosition - uScreenResolution * 0.5) * uZoom + uScreenResolution * 0.5;
        float radius = uSourcePos[i].z * zoom;
        float strength = uSourcePos[i].w;
        float kind = uSourceShape[i].x;
        float progress = uSourceShape[i].y;

        float2 offset = pixel - centre;
        float dist = max(length(offset), 0.001);
        float2 dir = offset / dist;
        float falloff = saturate(1 - dist / radius);

        float2 shift = float2(0, 0);
        float light = 0;

        if (kind < 0.5)
        {
            // Shockwave: a refracting band that runs outward and thins as it goes.
            float front = radius * progress;
            float width = radius * 0.1 + 14 * zoom;
            float band = (dist - front) / width;
            float weight = exp(-band * band) * (1 - progress);
            shift = -dir * strength * zoom * band * weight * 1.6;
            light = weight;
        }
        else if (kind < 1.5)
        {
            // Pinch: each pixel shows what lies further out, so space squeezes inward.
            // Progress is the untouched core, as a fraction of the radius, which keeps
            // the spell's own sprite from being squashed. Negative strength pushes out.
            float inner = radius * progress;
            float core = saturate((dist - inner) / (radius * 0.12 + 1));
            shift = offset * strength * falloff * falloff * core;
            light = falloff * falloff * core;
        }
        else if (kind < 2.5)
        {
            // Bulge: a glass dome that magnifies what is behind it, with a lit rim.
            float dome = saturate(1 - (dist * dist) / (radius * radius));
            shift = -offset * strength * dome;
            float rim = (dist - radius) / (radius * 0.07 + 2);
            light = exp(-rim * rim);
        }
        else if (kind < 3.5)
        {
            // Swirl: space turns around the centre, harder near the middle, with a
            // wobble that travels inward so it never looks frozen.
            float wobble = 1 + 0.25 * sin(uTime * 3 + dist / zoom * 0.025);
            float angle = strength * falloff * falloff * wobble;
            shift = Rotate(offset, angle) - offset;
            light = falloff * falloff * 0.5;
        }
        else if (kind < 4.5)
        {
            // Ripple: slow concentric waves, like a stone dropped in still water.
            float wave = sin(dist / zoom * 0.045 - uTime * 2.2);
            float edge = saturate(dist / (radius * 0.15));
            shift = dir * strength * zoom * wave * falloff * edge;
            light = saturate(wave) * falloff * edge;
        }
        else if (kind < 5.5)
        {
            // Heat haze: an uneven shimmer that climbs upward.
            float2 world = offset / zoom;
            float waveX = sin(world.y * 0.071 + uTime * 7.3) + sin(world.y * 0.023 + world.x * 0.011 + uTime * 4.1);
            float waveY = cos(world.x * 0.063 + uTime * 6.1) + sin(world.y * 0.037 + uTime * 9.0) * 0.5;
            shift = float2(waveX, waveY) * strength * zoom * falloff * 0.5;
            light = falloff * falloff * 0.35;
        }
        else
        {
            // Beam: the air on either side of a ray shivers and gets drawn toward it.
            float angle = uSourceShape[i].z;
            float len = uSourceShape[i].w * zoom;
            float2 local = Rotate(offset, -angle);
            float along = local.x;
            float across = local.y / radius;
            float profile = exp(-across * across);
            float span = saturate(along / (12 * zoom)) * saturate((len - along) / (60 * zoom));
            float weight = profile * span;
            float wobble = sin(along / zoom * 0.06 - uTime * 30) * strength * zoom;
            float squeeze = local.y * 0.35;
            shift = Rotate(float2(0, wobble + squeeze), angle) * weight;
            light = weight * 0.5;
        }

        displacement += shift;
        glow += uSourceTint[i].rgb * uSourceTint[i].a * light;
    }

    float4 original = tex2D(uImage0, coords);
    float4 warped = tex2D(uImage0, saturate((pixel + displacement) / uScreenResolution));
    warped.rgb += glow * warped.a;

    // Whole-screen grading: uProgress inverts the colours, uIntensity above zero
    // washes toward white and below zero darkens, and uColor.r drains the colour away.
    warped.rgb = lerp(warped.rgb, 1 - warped.rgb, saturate(uProgress));
    warped.rgb = warped.rgb * (1 + min(uIntensity, 0)) + max(uIntensity, 0);
    warped.rgb = lerp(warped.rgb, dot(warped.rgb, float3(0.299, 0.587, 0.114)).xxx, saturate(uColor.r));

    return lerp(original, warped, uOpacity);
}

technique Technique1
{
    pass DistortPass
    {
        PixelShader = compile ps_3_0 DistortPass();
    }
}
