// Stage C2/D probe: the scene depth read on tile, as an input attachment of the camera's own depth buffer (no depth
// copy), the way Unity 6.5+ offers it (_DEPTH_AS_INPUT_ATTACHMENT, FetchSceneDepth). Draws a tint that grows with the
// distance, so a shot shows whether the fetched depth is right. QuestDepthFetch draws it.
Shader "Hidden/PeakQuest/DepthFetchTest"
{
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

    half4 _PeakQuestFetchColor;
    float _PeakQuestFetchRange;

    half4 Tint(float rawDepth)
    {
        // A negative range: a flat tint (does the pass draw at all)
        if (_PeakQuestFetchRange < 0)
            return half4(_PeakQuestFetchColor.rgb, 0.3);
        float eye = LinearEyeDepth(rawDepth, _ZBufferParams);
        return half4(_PeakQuestFetchColor.rgb, saturate(eye / _PeakQuestFetchRange) * _PeakQuestFetchColor.a);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "DepthFetch"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            FRAMEBUFFER_INPUT_X_FLOAT(0);

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return Tint(LOAD_FRAMEBUFFER_X_INPUT(0, input.positionCS.xy).x);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthFetchMS"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            FRAMEBUFFER_INPUT_X_FLOAT_MS(0);

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                return Tint(LOAD_FRAMEBUFFER_INPUT_X_MS(0, 0, input.positionCS.xy).x);
            }
            ENDHLSL
        }
    }
}
