Shader "GD/FireParticle" {
	Properties {
		_Opacity ("Opacity", Range(0, 1)) = 1
		_ShadowStr ("ShadowStr", Range(0, 1)) = 0.5
		_DepthFadeDistance ("DepthFadeDistance", Float) = 1
		[RemapSliders] _DepthFadeSmoothstep ("Depth Fade Smoothstep", Vector) = (0,0,0,0)
		_Roundness ("Roundness", Float) = 0
		_RoundnessExp ("RoundnessExp", Float) = 1
		_Textureu ("Textureu", 2D) = "white" {}
		[Toggle( _FLIP_ON )] _Flip ("Flip", Float) = 0
		[RemapSliders] _AlphaRemap ("AlphaRemap", Vector) = (0,0,0,0)
		_TextureInfluence ("TextureInfluence", Float) = 0.5
		[HDR] _Color ("Color", Color) = (0,0,0,0)
		_DistortionTexture ("DistortionTexture", 2D) = "white" {}
		_DistortionScale ("DistortionScale", Float) = 1
		_Distortion ("Distortion", Float) = 0.1
		_DistortionScroll ("DistortionScroll", Vector) = (0,0,0,0)
		_TextureRotateSpeed ("Texture Rotate Speed", Float) = 0
		_SunGlowLighting ("Sun Glow Lighting", Float) = 0
		_Glow ("Glow", Float) = 0
		_BackgroundGlow ("Background Glow", Float) = 1
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}
		[HideInInspector] _PeakQuest ("PeakQuest", Float) = 1
	}

	// PEAK's GD/FireParticle rewritten for the Quest with stereo support (single pass instanced / multiview), from the
	// game's compiled Vulkan program (scripts/shader_spirv.py + scripts/clean_glsl.py, the Forward pass; vertex inputs:
	// uv0, colour, uv2 (custom data: y is the particle's rotation)): additive flames. _Textureu (rotating, distorted by
	// _DistortionTexture over the view direction; inverted with _FLIP_ON, a branch on the _Flip float in step with it in
	// every material) shapes a round flame, _Color plus a sun glow on the sun's side, lit by the light volume and the
	// shadow, a background glow from vertex colour, soft against the scene (the depth texture is the current eye's in
	// the transparent pass), times _Glow
	SubShader
	{
		Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
		LOD 200

		HLSLINCLUDE
		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

		CBUFFER_START(UnityPerMaterial)
			float4 _Color;
			float4 _Textureu_ST;
			float2 _AlphaRemap;
			float2 _DepthFadeSmoothstep;
			float2 _DistortionScroll;
			float _Opacity;
			float _ShadowStr;
			float _DepthFadeDistance;
			float _Roundness;
			float _RoundnessExp;
			float _Flip;
			float _TextureInfluence;
			float _DistortionScale;
			float _Distortion;
			float _TextureRotateSpeed;
			float _SunGlowLighting;
			float _Glow;
			float _BackgroundGlow;
		CBUFFER_END

		struct Attributes
		{
			float4 positionOS : POSITION;
			float3 normalOS : NORMAL;
			float4 uv0 : TEXCOORD0;
			float4 color : COLOR;
			float4 uv2 : TEXCOORD2;
			UNITY_VERTEX_INPUT_INSTANCE_ID
		};

		struct Varyings
		{
			float4 positionCS : SV_POSITION;
			float3 positionWS : TEXCOORD0;
			float3 normalWS : TEXCOORD1;
			float4 uv0 : TEXCOORD2;
			float4 uv2 : TEXCOORD3;
			float3 normalOS : TEXCOORD4;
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
			output.normalOS = input.normalOS;
			output.uv0 = input.uv0;
			output.uv2 = input.uv2;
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
			#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
			#pragma multi_compile_fragment _ _SHADOWS_SOFT

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
			#include "PeakQuestFog.hlsl"
			#pragma multi_compile_fragment _ PEAKQUEST_DEPTH_FETCH PEAKQUEST_DEPTH_FETCH_MS
			#include "PeakQuestSceneDepth.hlsl"

			TEXTURE2D(_Textureu); SAMPLER(sampler_Textureu);
			TEXTURE2D(_DistortionTexture); SAMPLER(sampler_DistortionTexture);

			half4 frag(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

				float3 positionWS = input.positionWS;
				float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);
				float2 uv = input.uv0.xy;

				Light light = GetMainLight(TransformWorldToShadowCoord(positionWS));
				float lightMax = max(max(light.color.r, light.color.g), light.color.b) + 1e-7;
				float3 lightTone = light.color / lightMax;

				// The texture: rotating, distorted by a texture over the view direction
				float2 distortUV = (float2(atan2(viewDirWS.x, viewDirWS.z), asin(viewDirWS.y)) * 0.15915494 + _TimeParameters.x * _DistortionScroll) * _DistortionScale;
				float distortion = SAMPLE_TEXTURE2D(_DistortionTexture, sampler_DistortionTexture, distortUV).r;
				float s, c;
				sincos(_TimeParameters.x * _TextureRotateSpeed, s, c);
				float2 texUV = uv * _Textureu_ST.xy + _Textureu_ST.zw - 0.5;
				texUV = float2(dot(texUV, float2(c, s)), dot(texUV, float2(-s, c))) + 0.5 + distortion * _Distortion;
				float tex = SAMPLE_TEXTURE2D(_Textureu, sampler_Textureu, texUV).r;
				tex = _Flip != 0 ? 1.0 - tex : tex;

				// A round flame, a background glow from vertex colour
				float centre = length(0.5 - uv);
				float round = pow(max(centre * _Roundness, 1e-6), _RoundnessExp);
				float alpha = (1.0 - min(round, 1.0)) * tex;
				float3 background = (1.0 - min(centre, 1.0) * 4.0) * input.color.rgb * input.color.a * _BackgroundGlow;

				// _Color plus a sun glow behind the flame, on the sun's side
				float3 flameNormal = viewDirWS * tex * (1.0 - round);
				float3 glow = lightTone * pow(saturate(dot(-_MainLightPosition.xyz, flameNormal)), 11.0) * lightMax * (1.0 - round);
				float2 rotation;
				sincos(input.uv2.y, rotation.x, rotation.y);
				float sunSide = dot(uv - 0.5, float2(-rotation.x, rotation.y)) + 0.5;
				sunSide = saturate(saturate(dot(_MainLightPosition.xz, input.normalOS.xz)) * _MainLightPosition.y * tex + sunSide);
				float3 color = glow * lerp(1.0 - _SunGlowLighting, 1.0, sunSide) + _Color.rgb;

				// Lit by the light volume, shadowed, vertex colour
				float shadow = lerp(1.0, light.shadowAttenuation * light.distanceAttenuation, _ShadowStr);
				color *= shadow * LightVolume(positionWS + normalize(input.normalWS) * 2.0).rgb * input.color.rgb * tex * _TextureInfluence;
				color = saturate(color * smoothstep(0.0, 1.0, saturate((alpha - _AlphaRemap.x) / (_AlphaRemap.y - _AlphaRemap.x))));
				color = (color + background * 0.1) * input.color.a * _Opacity;

				// Soft against the scene
				float sceneDepth = LinearEyeDepth(PEAKQUEST_SCENE_DEPTH(_CameraDepthTexture, sampler_CameraDepthTexture, GetNormalizedScreenSpaceUV(input.positionCS)), _ZBufferParams);
				float fade = min(abs((sceneDepth - LinearEyeDepth(input.positionCS.z, _ZBufferParams)) / _DepthFadeDistance), 1.0);
				color = saturate(color * Remap(fade, _DepthFadeSmoothstep));
				return half4(color * _Glow, 1.0);
			}
			ENDHLSL
		}
	}
	FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
