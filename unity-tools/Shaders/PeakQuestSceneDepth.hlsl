// The scene depth for the game's transparent shaders that read the camera's depth copy (fog volumes, soft particles,
// water, lava). The on-tile frame (roadmap C2) has no copy: QuestTransparents draws the transparents with the depth
// buffer as an input attachment and PEAKQUEST_DEPTH_FETCH (or _MS with MSAA) on, and the depth of the pixel being
// drawn is read on tile. Without the keyword the copy is sampled as before.
//   #pragma multi_compile_fragment _ PEAKQUEST_DEPTH_FETCH PEAKQUEST_DEPTH_FETCH_MS
//   #include "PeakQuestSceneDepth.hlsl"
//   float raw = PEAKQUEST_SCENE_DEPTH(_CameraDepthTexture, sampler_x, uv);
// The fetch reads the pixel being drawn whatever uv says: the shaders that look at other pixels (edge outlines,
// refraction offsets) get the depth under the pixel instead.
#ifndef PEAKQUEST_SCENE_DEPTH_INCLUDED
#define PEAKQUEST_SCENE_DEPTH_INCLUDED

#if defined(PEAKQUEST_DEPTH_FETCH_MS)
    FRAMEBUFFER_INPUT_X_FLOAT_MS(0);
    #define PEAKQUEST_SCENE_DEPTH(tex, smp, uv) (LOAD_FRAMEBUFFER_INPUT_X_MS(0, 0, float2(0, 0)).x)
#elif defined(PEAKQUEST_DEPTH_FETCH)
    FRAMEBUFFER_INPUT_X_FLOAT(0);
    #define PEAKQUEST_SCENE_DEPTH(tex, smp, uv) (LOAD_FRAMEBUFFER_X_INPUT(0, float2(0, 0)).x)
#else
    #define PEAKQUEST_SCENE_DEPTH(tex, smp, uv) (SAMPLE_TEXTURE2D_X(tex, smp, uv).x)
#endif

// The scene colour (_CameraOpaqueTexture) for the shaders that refract or bend the scene behind them (water, glass,
// hazes, shockwaves) or tint it (the rain, fall and curse overlays). The on-tile frame has no opaque copy, and the
// colour being drawn cannot be read on tile while it is also written. So the stand-in comes from the blend these
// shaders draw with (SrcAlpha OneMinusSrcAlpha): the fragment runs twice, with the scene black and with it white,
//   PeakQuestSceneStandIn = 0.0; Ffrag_main(); float4 out0 = F_out;
//   PeakQuestSceneStandIn = 1.0; Ffrag_main(); F_out = PeakQuestFromTwo(out0, F_out);
// and the difference says how much of the scene shows through (-> alpha) and what is laid over it (-> colour).
// A haze or a shockwave (out = the scene, bent) comes out see-through and draws nothing; water and glass come out
// as plain transparency; a coloured tint of the scene comes out grey. The bending is lost. The compiler shares
// everything that does not depend on the scene colour between the two runs.
//   float3 scene = PEAKQUEST_SCENE_COLOR(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, uv);
#if defined(PEAKQUEST_DEPTH_FETCH) || defined(PEAKQUEST_DEPTH_FETCH_MS)
    #define PEAKQUEST_ON_TILE 1
    static float PeakQuestSceneStandIn;
    #define PEAKQUEST_SCENE_COLOR(tex, smp, uv) (PeakQuestSceneStandIn.xxx)
#else
    #define PEAKQUEST_SCENE_COLOR(tex, smp, uv) (SAMPLE_TEXTURE2D_X(tex, smp, uv).xyz)
#endif

// out0: the fragment with the scene black, out1: with it white. The blend gives a * F(scene) + (1 - a) * scene, and
// with F affine in the scene that is a * out0 + (1 - a + a * (out1 - out0)) * scene. The scene's factor becomes one
// grey 1 - alpha (its mean), and the colour what is added over it, divided by alpha. What is only added over a
// fully see-through scene (a glow in a haze) is lost with it.
float4 PeakQuestFromTwo(float4 out0, float4 out1)
{
    float a = saturate(out0.a);
    float3 through = saturate(1.0 - a + a * (out1.rgb - out0.rgb));
    float alpha = saturate(1.0 - dot(through, 1.0 / 3.0));
    float3 added = a * max(out0.rgb, 0.0);
    return float4(alpha > 1e-3 ? min(added / alpha, 16.0) : 0.0, alpha);
}

#endif
