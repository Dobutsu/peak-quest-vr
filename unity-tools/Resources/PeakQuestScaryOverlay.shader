// The Scoutmaster's effect (the game's full-screen pass M_VFX_Scary, Shader Graphs/Scary) for the on-tile frame.
// The game's pass reads the frame's colour, which the on-tile frame does not have, so with him near the port fell
// back to the frame as built: +8 ms of GPU, 35 -> 31 frames a second (Level_101, 14.11). What the game's shader does:
// the scene darkened with the distance (x^5 of a blend of 1 - d/500 and 1 - d/100), times the film grain, then
// posterized to 6 levels with a dither; all of it mixed in by _Strength. Here the same darkening and grain as one
// blended full-screen triangle (out = added + scene * factor), drawn by QuestTransparents with the depth read on
// tile. The posterization is lost: it needs the colour. QuestScary draws it.
Shader "Hidden/PeakQuest/ScaryOverlay"
{
    Properties
    {
        [NoScaleOffset] _Grain ("Grain", 2D) = "gray" {}
        _Strength ("Strength", Range(0, 1)) = 0
        _GrainMult ("GrainMult", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+900" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZTest Always ZWrite Off Cull Off
            Blend One SrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ PEAKQUEST_DEPTH_FETCH PEAKQUEST_DEPTH_FETCH_MS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Shader/PeakQuestSceneDepth.hlsl"

            TEXTURE2D(_Grain); SAMPLER(sampler_Grain);
            TEXTURE2D_X_FLOAT(_CameraDepthTexture); SAMPLER(sampler_CameraDepthTexture);
            CBUFFER_START(UnityPerMaterial)
                float _Strength;
                float _GrainMult;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                // the mesh is one triangle already in clip space: (-1,-1) (3,-1) (-1,3)
                output.positionCS = float4(input.positionOS.xy, UNITY_NEAR_CLIP_VALUE, 1.0);
                output.uv = input.positionOS.xy * 0.5 + 0.5;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float raw = PEAKQUEST_SCENE_DEPTH(_CameraDepthTexture, sampler_CameraDepthTexture, input.uv);
                float distance = LinearEyeDepth(raw, _ZBufferParams);
                float2 fade = saturate(1.0 - distance * float2(0.002, 0.01));
                float dark = lerp(fade.x, fade.y, 0.2);
                dark = dark * dark * dark * dark * dark;
                // the game's grain: a new offset 24 times a second
                float seed = frac(sin(dot(round(_Time.y * 24.0).xx, float2(12.9898, 78.233))) * 43758.546875);
                float2 grainUv = float2(input.uv.x, input.uv.y * _ScreenParams.y / _ScreenParams.x) * 2.0 + seed;
                float grain = _GrainMult * (SAMPLE_TEXTURE2D(_Grain, sampler_Grain, grainUv).x - 0.5) + 0.5;
                float factor = dark * (grain * 1.9 + 0.1);
                float added = grain * 0.06;
                return half4((added * _Strength).xxx, lerp(1.0, factor, _Strength));
            }
            ENDHLSL
        }
    }
}
