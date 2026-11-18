Shader "BlowParticle" {
	Properties {
		[HideInInspector] _AlphaCutoff ("Alpha Cutoff ", Range(0, 1)) = 0.5
		[HideInInspector] _EmissionColor ("Emission Color", Color) = (1,1,1,1)
		_Texture ("Texture", 2D) = "white" {}
		_Scroll ("Scroll", Vector) = (0,0,0,0)
		_Dist ("Dist", Float) = 0
		_ScreenDistort ("ScreenDistort", Float) = 0
		_Scale ("Scale", Vector) = (1,1,0,0)
		[RemapSliders] _T_Remap ("T_Remap", Vector) = (0,1,0,0)
		[RemapSliders] _Line_Remap ("Line_Remap", Vector) = (0,1,0,0)
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}
		[ToggleOff] [HideInInspector] _ReceiveShadows ("Receive Shadows", Float) = 1
		[HideInInspector] _PeakQuest ("PeakQuest", Float) = 1
	}

	// PEAK's BlowParticle rewritten for the Quest with stereo support (single pass instanced / multiview), from the game's
	// compiled Vulkan program (scripts/shader_spirv.py + scripts/clean_glsl.py, the Forward pass): a gust: a round, scrolling texture blob (vertex colour red offsets it, alpha fades it) that bends the scene behind (_CameraOpaqueTexture, the current eye's in the transparent pass) by _ScreenDistort and lightens it into lines (vertex colour green, _Line_Remap)
	SubShader
	{
		Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
		LOD 200

		HLSLINCLUDE
		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

		CBUFFER_START(UnityPerMaterial)
			float2 _Scroll;
			float2 _Scale;
			float2 _T_Remap;
			float2 _Line_Remap;
			float _Dist;
			float _ScreenDistort;
		CBUFFER_END

		struct Attributes
		{
			float4 positionOS : POSITION;
			float4 color : COLOR;
			float2 uv : TEXCOORD0;
			UNITY_VERTEX_INPUT_INSTANCE_ID
		};

		struct Varyings
		{
			float4 positionCS : SV_POSITION;
			float2 uv : TEXCOORD0;
			float4 color : COLOR;
			UNITY_VERTEX_OUTPUT_STEREO
		};

		Varyings vert(Attributes input)
		{
			Varyings output = (Varyings)0;
			UNITY_SETUP_INSTANCE_ID(input);
			UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
			output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
			output.uv = input.uv;
			output.color = input.color;
			return output;
		}
		ENDHLSL

		Pass
		{
			Name "Forward"
			Tags { "LightMode" = "UniversalForwardOnly" }
			Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
			ZWrite Off

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
			#pragma multi_compile_fragment _ PEAKQUEST_DEPTH_FETCH PEAKQUEST_DEPTH_FETCH_MS
			#include "PeakQuestSceneDepth.hlsl"

			TEXTURE2D(_Texture); SAMPLER(sampler_Texture);

			float Remap(float x, float2 range) { return saturate((x - range.x) / (range.y - range.x)); }

			half4 fragScene(Varyings input)
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
				float2 uv = input.uv;
				float round = 1.0 - min(length(0.5 - uv) * 2.0, 1.0);
				float2 scroll = _Scroll * _TimeParameters.x;
				float warp = SAMPLE_TEXTURE2D(_Texture, sampler_Texture, (scroll * 1.5 + uv) * _Scale).r * _Dist;
				float tex = SAMPLE_TEXTURE2D(_Texture, sampler_Texture, (scroll + uv) * _Scale + warp + input.color.r).r;
				float mask = min(smoothstep(0.0, 1.0, saturate((lerp(round, tex, 0.5) - 0.2) * 5.0)), 1.0);
				clip(input.color.a * mask - 0.01);

				float distort = tex * _ScreenDistort * mask * smoothstep(0.0, 1.0, Remap(tex, _T_Remap));
				float2 screenUV = min(GetNormalizedScreenSpaceUV(input.positionCS) + distort * input.color.a, 1.0 - _CameraOpaqueTexture_TexelSize.xy * 0.5);
				float3 scene = PEAKQUEST_SCENE_COLOR(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, screenUV);
				return half4(lerp(scene, 1.0, smoothstep(0.0, 1.0, Remap(tex * input.color.g, _Line_Remap))), mask * input.color.a);
			}

			half4 frag(Varyings input) : SV_Target
			{
			#if defined(PEAKQUEST_ON_TILE)
				// No opaque copy on tile: the scene black, then white, and the blend's stand-in from the two
				PeakQuestSceneStandIn = 0.0;
				float4 out0 = fragScene(input);
				PeakQuestSceneStandIn = 1.0;
				return PeakQuestFromTwo(out0, fragScene(input));
			#else
				return fragScene(input);
			#endif
			}
			ENDHLSL
		}
	}
	FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
