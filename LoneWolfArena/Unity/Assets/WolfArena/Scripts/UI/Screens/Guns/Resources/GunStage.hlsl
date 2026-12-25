// Guns lane: the place where the gun of the page GUNS turns: the page's own ink, a pool of warm light behind the gun, and under
// it a dark wet plate. Used by the ground itself (GunGround.shader) and by the gun's reflection in the plate (GunShow.shader).
#ifndef GUN_STAGE_INCLUDED
#define GUN_STAGE_INCLUDED

// The window: xy its middle seen from the gun's middle (in windows), z how much closer the eye is, w the plate's place under the
// gun's middle (in windows' heights).
float3 GunGround(float2 uv, float4 window)
{
    float2 p = (uv - 0.5) / window.z + window.xy;       // from the gun's middle, in windows
    const float3 ink = float3(0.0044, 0.0168, 0.0222);
    float2 a = (p - float2(-0.05, 0.05)) * float2(1.55, 1.75);
    float3 c = ink * 0.80 + float3(0.050, 0.047, 0.036) * exp(-dot(a, a) * 4.6);
    // the plate: darker than the wall from its far edge on, with the lamp's long shine on it
    float d = window.w + 0.075 - p.y;
    c = lerp(c, ink * 0.30 + float3(0.0010, 0.0012, 0.0010), smoothstep(0.0, 0.085, d) * 0.88);
    float2 s = float2(p.x + 0.03, p.y - window.w + 0.012) * float2(2.5, 21.0);
    c += float3(0.060, 0.047, 0.029) * exp(-dot(s, s)) * smoothstep(0.0, 0.05, d);
    float e = (p.y - window.w - 0.052) * 190.0;
    c += float3(0.020, 0.026, 0.026) * exp(-e * e) * exp(-p.x * p.x * 9.0);      // (its far edge catches the sky)
    return c;
}

// Light to the glass: the brightest parts roll off instead of burning out.
float3 GunFilm(float3 light)
{
    return saturate(light * (2.51 * light + 0.03) / (light * (2.43 * light + 0.59) + 0.14));
}

// Where a corner is in the window, 0 to 1 from the bottom left, whichever way up the picture is drawn.
float3 GunScreen(float4 clip)
{
    return float3(clip.x, clip.y * _ProjectionParams.x, clip.w);
}

float2 GunWindowPlace(float3 screen)
{
    return screen.xy / screen.z * 0.5 + 0.5;
}
#endif
