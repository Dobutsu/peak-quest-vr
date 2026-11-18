Shader "SmokeParticleSimple" {
	Properties {
		_Opacity ("Opacity", Range(0, 1)) = 1
		_ShadowStr ("ShadowStr", Range(0, 1)) = 0.5
		_DepthFadeDistance ("DepthFadeDistance", Float) = 1
		_Roundness ("Roundness", Float) = 0
		_RoundnessExp ("RoundnessExp", Float) = 1
		_Textureu ("Textureu", 2D) = "white" {}
		_TexScroll ("TexScroll", Vector) = (0,0,0,0)
		[Toggle( _FLIP_ON )] _Flip ("Flip", Float) = 0
		[RemapSliders] _AlphaRemap ("AlphaRemap", Vector) = (0,0,0,0)
		_TextureInfluence ("TextureInfluence", Range(0, 1)) = 0.5
		[HDR] _Color ("Color", Color) = (0,0,0,0)
		[HDR] _Color2 ("Color2", Color) = (0,0,0,0)
		[RemapSliders] _Color2Remap ("Color2Remap", Vector) = (1,1,0,0)
		[HDR] _Color3 ("Color3", Color) = (0,0,0,0)
		[RemapSliders] _Color3Remap ("Color3Remap", Vector) = (1,1,0,0)
		_TextureRotateSpeed ("Texture Rotate Speed", Float) = 0
		_SunGlowLighting ("Sun Glow Lighting", Float) = 0
		[RemapSliders] _FinalAlphaRemap ("FinalAlphaRemap", Vector) = (0,1,0,0)
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}
		[HideInInspector] _PeakQuest ("PeakQuest", Float) = 1
	}

	// PEAK's SmokeParticleSimple (SmokeParticle without the distortion texture) rewritten for the Quest with stereo
	// support (single pass instanced / multiview), from the
	// game's compiled Vulkan program (scripts/shader_spirv.py + scripts/clean_glsl.py, the Forward pass; vertex inputs:
	// colour, uv0, uv2 (custom data: y is the particle's rotation)):
	//   - _Textureu (rotating, scrolling) shapes a round puff
	//     (_Roundness), coloured _Color -> _Color2 and lit on the sun's side towards _Color3, tinted by the sky's
	//     gradient along a normal from the view direction, a sun glow behind it;
	//   - the light volume as ambient, shadowed (_ShadowStr), vertex colour; the game's fog on top (PeakQuestFog.hlsl,
	//     its far fog from 50 m); soft against the scene (_DepthFadeDistance: the depth texture is the current eye's in
	//     the transparent pass), faded within 0.5-3 m of the eye and in the fog sphere
	//   (_FLIP_ON is a branch on the _Flip float: all materials keep them in step)
	SubShader
	{
		Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
		LOD 200

		HLSLINCLUDE
		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

		CBUFFER_START(UnityPerMaterial)
			float4 _Textureu_ST;
			float4 _Color;
			float4 _Color2;
			float4 _Color3;
			float2 _TexScroll;
			float2 _AlphaRemap;
			float2 _Color2Remap;
			float2 _Color3Remap;
			float2 _FinalAlphaRemap;
			float _Opacity;
			float _ShadowStr;
			float _DepthFadeDistance;
			float _Roundness;
			float _RoundnessExp;
			float _Flip;
			float _TextureInfluence;
			float _TextureRotateSpeed;
			float _SunGlowLighting;
		CBUFFER_END

		struct Attributes
		{
			float4 positionOS : POSITION;
			float3 normalOS : NORMAL;
			float4 color : COLOR;
			float4 uv0 : TEXCOORD0;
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
			Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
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

			half4 frag(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

				float3 positionWS = input.positionWS;
				float3 normalWS = normalize(input.normalWS);
				float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);
				float distance = length(_WorldSpaceCameraPos - positionWS);
				float2 uv = input.uv0.xy;

				Light light = GetMainLight(TransformWorldToShadowCoord(positionWS));
				float lightMax = max(max(light.color.r, light.color.g), light.color.b) + 1e-7;
				float3 lightTone = light.color / lightMax;

				// The texture: rotating, scrolling
				float s, c;
				sincos(_TimeParameters.x * _TextureRotateSpeed, s, c);
				float2 texUV = uv * _Textureu_ST.xy + _Textureu_ST.zw - 0.5;
				texUV = float2(dot(texUV, float2(c, s)), dot(texUV, float2(-s, c))) + 0.5;
				texUV += _TimeParameters.x * _TexScroll;
				float tex = SAMPLE_TEXTURE2D(_Textureu, sampler_Textureu, texUV).r;
				float texInfluence = lerp(1.0, tex, _TextureInfluence);

				// A round puff
				float round = pow(max(length(0.5 - uv) * _Roundness, 1e-6), _RoundnessExp);
				float alpha = saturate((tex - round - _AlphaRemap.x) / (_AlphaRemap.y - _AlphaRemap.x));

				// Sky tint along a normal from the view direction, a sun glow behind the puff
				float3 puffNormal = viewDirWS * (_Flip != 0 ? texInfluence : tex) * (1.0 - round);
				float3 sky = lerp(SkyGradient(puffNormal), 0.6981132, 0.6);
				float3 glow = lightTone * pow(saturate(dot(-_MainLightPosition.xyz, puffNormal)), 11.0) * lightMax * (1.0 - round);

				// Colours, lit on the sun's side (the particle's rotation turns the UVs)
				float3 color = lerp(_Color.rgb, _Color2.rgb, Remap(tex, _Color2Remap)) * sky;
				float2 rotation;
				sincos(input.uv2.y, rotation.x, rotation.y);
				float sunSide = dot(uv - 0.5, float2(-rotation.x, rotation.y)) + 0.5;
				sunSide = saturate(saturate(dot(_MainLightPosition.xz, input.normalOS.xz)) * _MainLightPosition.y * tex + sunSide);
				color = lerp(color, lightTone + _Color3.rgb, Remap(tex, _Color3Remap) * sunSide);
				color += glow * lerp(1.0 - _SunGlowLighting, 1.0, sunSide);

				// The light volume as ambient, shadowed, vertex colour
				float shadow = lerp(1.0, light.shadowAttenuation * light.distanceAttenuation, _ShadowStr);
				color *= LightVolume(positionWS + normalWS * 2.0).rgb * shadow * input.color.rgb * texInfluence;

				float3 fogColor;
				float fogAmount;
				GameFog(positionWS, normalWS, viewDirWS, distance, lightTone, fogColor, fogAmount, 50.0);
				color = lerp(color, fogColor, fogAmount);

				// Opacity: soft against the scene, faded near the eye and in the fog sphere
				alpha = (smoothstep(0.0, 1.0, alpha) * _Opacity * input.color.a - _FinalAlphaRemap.x) / (_FinalAlphaRemap.y - _FinalAlphaRemap.x);
				float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
				float depthFade = min(abs((LinearEyeDepth(PEAKQUEST_SCENE_DEPTH(_CameraDepthTexture, sampler_CameraDepthTexture, screenUV), _ZBufferParams) - LinearEyeDepth(input.positionCS.z, _ZBufferParams)) / _DepthFadeDistance), 1.0);
				alpha *= depthFade * Smooth01((distance - 0.5) * 0.4);
				float sphere = Smooth01((_FogSphereSize - length(positionWS - FogCenter) + 5.0) * 0.1) - 1.0;
				float cameraInside = _FogSphereSize - length(_WorldSpaceCameraPos - FogCenter);
				sphere = (Smooth01((cameraInside - 70.0) * -0.025) * sphere + 1.0) * Smooth01((cameraInside + 12.0) / 12.0) - 1.0;
				alpha *= FogEnabled * sphere * Smooth01((distance - 5.0) / 8.0) + 1.0;
				return half4(color, saturate(alpha));
			}
			ENDHLSL
		}
	}
	FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
