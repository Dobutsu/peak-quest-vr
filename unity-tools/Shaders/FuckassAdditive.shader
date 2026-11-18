Shader "FuckassAdditive" {
	Properties {
		_Tex ("Tex", 2D) = "white" {}
		[HDR] _Color ("Color", Color) = (0,0,0,0)
		[Toggle] _Fresnel ("Fresnel", Float) = 0
		[RemapSliders] _FresnelRange ("Fresnel Range", Vector) = (0,1,0,0)
		_FogDistanceOffset ("Fog Distance Offset", Float) = 0
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}
		[ToggleUI] [HideInInspector] _AddPrecomputedVelocity ("Add Precomputed Velocity", Float) = 1
		[HideInInspector] _XRMotionVectorsPass ("_XRMotionVectorsPass", Float) = 1
		[HideInInspector] _PeakQuest ("PeakQuest", Float) = 1
	}

	// PEAK's FuckassAdditive rewritten for the Quest with stereo support (single pass instanced / multiview), from the
	// game's compiled Vulkan program (scripts/shader_spirv.py + scripts/clean_glsl.py, the Forward pass; vertex inputs:
	// colour, uv0): additive _Tex times _Color and vertex colour, optionally brighter at grazing angles (_Fresnel,
	// _FresnelRange), soft against the scene (the depth texture is the current eye's in the transparent pass), fading
	// into the game's fog (PeakQuestFog.hlsl; _FogDistanceOffset moves its far fog)
	SubShader
	{
		Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
		LOD 200

		HLSLINCLUDE
		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

		CBUFFER_START(UnityPerMaterial)
			float4 _Color;
			float4 _Tex_ST;
			float2 _FresnelRange;
			float _Fresnel;
			float _FogDistanceOffset;
		CBUFFER_END

		struct Attributes
		{
			float4 positionOS : POSITION;
			float3 normalOS : NORMAL;
			float4 color : COLOR;
			float2 uv : TEXCOORD0;
			UNITY_VERTEX_INPUT_INSTANCE_ID
		};

		struct Varyings
		{
			float4 positionCS : SV_POSITION;
			float3 positionWS : TEXCOORD0;
			float3 normalWS : TEXCOORD1;
			float2 uv : TEXCOORD2;
			float4 color : COLOR;
			UNITY_VERTEX_OUTPUT_STEREO
		};

		Varyings vert(Attributes input)
		{
			Varyings output = (Varyings)0;
			UNITY_SETUP_INSTANCE_ID(input);
			UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
			output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
			output.positionCS = TransformWorldToHClip(output.positionWS);
			output.normalWS = TransformObjectToWorldNormal(input.normalOS);
			output.uv = input.uv;
			output.color = input.color;
			return output;
		}
		ENDHLSL

		Pass
		{
			Name "Forward"
			Tags { "LightMode" = "UniversalForwardOnly" }
			Blend One One
			ZWrite Off

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
			#include "PeakQuestFog.hlsl"
			#pragma multi_compile_fragment _ PEAKQUEST_DEPTH_FETCH PEAKQUEST_DEPTH_FETCH_MS
			#include "PeakQuestSceneDepth.hlsl"

			TEXTURE2D(_Tex); SAMPLER(sampler_Tex);

			half4 frag(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

				float3 positionWS = input.positionWS;
				float3 normalWS = normalize(input.normalWS);
				float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);
				float distance = length(_WorldSpaceCameraPos - positionWS);

				float fresnel = min(pow(max(1.0 - dot(normalWS, viewDirWS), 1e-6), 2.42), 1.0);
				float3 color = SAMPLE_TEXTURE2D(_Tex, sampler_Tex, input.uv * _Tex_ST.xy + _Tex_ST.zw).rgb * input.color.rgb * _Color.rgb * input.color.a;
				color *= _Fresnel != 0 ? lerp(_FresnelRange.x, _FresnelRange.y, fresnel) : 1.0;

				// Soft against the scene (over half a metre)
				float sceneDepth = LinearEyeDepth(PEAKQUEST_SCENE_DEPTH(_CameraDepthTexture, sampler_CameraDepthTexture, GetNormalizedScreenSpaceUV(input.positionCS)), _ZBufferParams);
				color *= saturate((sceneDepth - LinearEyeDepth(input.positionCS.z, _ZBufferParams)) * 2.0) * 0.5;

				// Fades into the fog
				Light light = GetMainLight();
				float lightMax = max(max(light.color.r, light.color.g), light.color.b) + 1e-7;
				float3 fogColor;
				float fogAmount;
				GameFog(positionWS, normalWS, viewDirWS, distance, light.color / lightMax, fogColor, fogAmount, -_FogDistanceOffset);
				return half4(color * (1.0 - fogAmount), 1.0);
			}
			ENDHLSL
		}
	}
	FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
