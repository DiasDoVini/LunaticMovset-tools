// Screen filter that renders the black hole: a Schwarzschild shadow, a thin accretion
// disk, and the scene behind bent around them. Ported from the ray-marching approach of
// judgementh's BlackHole renderer: every pixel near the hole traces a light ray through
// the hole's gravity, collecting disk light each time the ray crosses the disk plane and
// sampling the screen in the direction it escapes. Far from the hole the ray is replaced
// by the weak-field formula, which is cheap and joins the traced region seamlessly.
//
// Units: the Schwarzschild radius is 1, so the photon sphere sits at 1.5 and the shadow
// seen from afar has a radius of 3*sqrt(3)/2.
//
// Parameters arrive through Terraria's ScreenShaderData:
//   uTargetPosition   hole centre, world pixels
//   uIntensity        shadow radius on screen, world pixels
//   uProgress         accretion disk brightness, 0 hides the disk
//   uDirection.x      frame-dragging swirl applied to the background
//   uDirection.y      camera elevation above the disk plane, radians
//   uColor            hot inner disk colour
//   uSecondaryColor   cool outer disk colour
//   uTime             disk rotation
//   uOpacity          overall blend, faded in and out by the filter manager

sampler uImage0 : register(s0);

float3 uColor;
float3 uSecondaryColor;
float uOpacity;
float uTime;
float uIntensity;
float uProgress;
float2 uScreenResolution;
float2 uScreenPosition;
float2 uTargetPosition;
float2 uDirection;
float2 uZoom;

static const float ShadowRadius = 2.598;
static const float CameraDistance = 12;
static const float DiskInner = 3;
static const float DiskOuter = 9;
static const float DiskOpacity = 0.65;
static const int Steps = 90;

// Screen distances, in shadow radii, where the traced region hands over to the formula
// and where the effect fades out entirely.
static const float TraceReach = 4.2;
static const float BlendReach = 5;
static const float FadeReach = 11;

// Weak field: a ray passing at impact b is bent by 2/b, which on screen pulls a pixel at
// distance p in toward the centre by EinsteinSquared / p.
static const float EinsteinSquared = 2 * CameraDistance / (ShadowRadius * ShadowRadius);

float2 Swirl(float2 v, float p)
{
    // Frame dragging, strongest near the hole and fading as 1/p^2.
    float angle = -uDirection.x / max(p * p, 1);
    float s = sin(angle);
    float c = cos(angle);
    return float2(v.x * c - v.y * s, v.x * s + v.y * c);
}

float4 SampleScreen(float2 pixel)
{
    return tex2D(uImage0, saturate(pixel / uScreenResolution));
}

float3 DiskLight(float3 hit, float3 rayDir)
{
    float r = length(hit.xz);

    if (r < DiskInner || r > DiskOuter)
    {
        return float3(0, 0, 0);
    }

    float t = (r - DiskInner) / (DiskOuter - DiskInner);
    float angle = atan2(hit.z, hit.x);
    float logR = log(r);

    // Streaks that wind around the disk and drift with its rotation.
    float streaks = 0.55 + 0.25 * sin(angle * 7 + logR * 16 - uTime * 3.1) + 0.2 * sin(angle * 3 - logR * 9 - uTime * 1.7);

    // Doppler beaming: the side orbiting toward the viewer is brighter.
    float3 orbit = float3(-hit.z, 0, hit.x) / r;
    float doppler = saturate(1 + 0.65 * dot(orbit, -rayDir));

    float edge = smoothstep(0, 0.08, t);
    float falloff = pow(1 - t, 1.6);
    float3 colour = lerp(uColor, uSecondaryColor, sqrt(t));

    return colour * streaks * doppler * doppler * edge * falloff * 2.2;
}

float4 LensPass(float2 coords : TEXCOORD0) : COLOR0
{
    // The screen is zoomed around its middle, so map the world centre the same way.
    float2 centre = (uTargetPosition - uScreenPosition - uScreenResolution * 0.5) * uZoom + uScreenResolution * 0.5;
    float2 offset = coords * uScreenResolution - centre;
    float dist = max(length(offset), 0.001);
    float shadow = max(uIntensity * uZoom.x, 1);
    float p = dist / shadow;

    float4 original = tex2D(uImage0, coords);

    if (p > FadeReach)
    {
        return original;
    }

    float2 radial = offset / dist;

    // Weak-field image: cheap, and good enough once the ray passes far from the hole.
    float weakP = p - EinsteinSquared / p;
    float4 weak = SampleScreen(centre + Swirl(radial * weakP, p) * shadow);

    if (p > BlendReach)
    {
        float fade = smoothstep(FadeReach, BlendReach, p);
        return lerp(original, lerp(original, weak, fade), uOpacity);
    }

    // Camera sits above the disk plane, looking at the hole.
    float elevation = uDirection.y;
    float3 camPos = float3(0, sin(elevation), -cos(elevation)) * CameraDistance;
    float3 forward = -normalize(camPos);
    float3 right = float3(1, 0, 0);
    float3 up = cross(forward, right);

    // Screen y grows downward, so it maps to -up.
    float2 view = offset / shadow * ShadowRadius / CameraDistance;
    float3 dir = normalize(forward + right * view.x - up * view.y);

    float3 pos = camPos;
    float3 hVec = cross(pos, dir);
    float h2 = dot(hVec, hVec);

    float3 light = float3(0, 0, 0);
    float transmittance = 1;
    float captured = 0;
    float diskStrength = uProgress;

    [loop] for (int i = 0; i < Steps; i++)
    {
        float r2 = dot(pos, pos);
        float r = sqrt(r2);

        if (r < 1)
        {
            captured = 1;
            break;
        }

        // Smaller steps near the hole, where the path bends hardest.
        float dt = clamp(0.1 * r, 0.03, 0.9);
        float3 acc = -1.5 * h2 * pos / (r2 * r2 * r);
        float3 previous = pos;

        dir += acc * dt;
        pos += dir * dt;

        // Crossing the disk plane: add its light and let it hide what lies behind.
        if (previous.y * pos.y < 0)
        {
            float crossing = previous.y / (previous.y - pos.y);
            float3 hit = lerp(previous, pos, crossing);
            float3 emitted = DiskLight(hit, normalize(dir)) * diskStrength;

            light += emitted * transmittance;

            if (dot(emitted, emitted) > 0)
            {
                transmittance *= 1 - DiskOpacity * diskStrength;
            }
        }

        // Well past the hole and heading away: the path is effectively straight now.
        if (r > CameraDistance * 1.5 && dot(pos, dir) > 0)
        {
            break;
        }
    }

    float3 background = float3(0, 0, 0);

    if (captured < 0.5)
    {
        // Project the escape direction back onto the screen.
        float3 escaped = normalize(dir);
        float along = max(dot(escaped, forward), 0.1);
        float2 angle = float2(dot(escaped, right), -dot(escaped, up)) / along;
        float2 screen = angle * CameraDistance / ShadowRadius;
        background = SampleScreen(centre + Swirl(screen, p) * shadow).rgb;
    }

    float3 traced = background * transmittance + light;

    // Hand over to the weak-field image before the traced region ends.
    float handover = smoothstep(TraceReach, BlendReach, p);
    float3 result = lerp(traced, weak.rgb, handover);

    return lerp(original, float4(result, original.a), uOpacity);
}

technique Technique1
{
    pass LensPass
    {
        PixelShader = compile ps_3_0 LensPass();
    }
}
