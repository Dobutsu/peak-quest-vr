Shader "GD/Face Cards" {
	Properties {
		_SpecularPower ("Specular Power", Float) = 1
		_AddSpecular ("Add Specular", Float) = 0
		_NoShadowSpec ("No Shadow Spec", Float) = 0
		_MainTex ("MainTex", 2D) = "black" {}
		_TalkSprite ("TalkSprite", 2D) = "black" {}
		_BlushTex ("Blush Tex", 2D) = "black" {}
		_BaseScale ("Base Scale", Float) = 1
		_Scale ("Scale", Vector) = (1,1,0,0)
		[Toggle( _ISEYES_ON )] _IsEyes ("IsEyes", Float) = 0
		[Toggle] _ShaderEyeTracking ("Shader Eye Tracking", Float) = 0
		_EyePosition ("Eye Position", Vector) = (0,0,0,0)
		_PupilScale ("Pupil Scale", Range(0.5, 3)) = 1
		_Spin ("Spin", Float) = 0
		_Opacity ("Opacity", Range(0, 1)) = 1
		_SkinColor ("Skin Color", Color) = (0,0,0,0)
		_VertexGhost1 ("VertexGhost", Float) = 0
		[Toggle] _UseTalkSprites ("UseTalkSprites", Float) = 0
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}
		[HideInInspector] _AlphaClip ("__clip", Float) = 0
		[HideInInspector] _PeakQuest ("PeakQuest", Float) = 1
	}

	// PEAK's GD/Face Cards (the scouts' faces) rewritten for the Quest with stereo support (single pass instanced /
	// multiview), from the game's compiled Vulkan programs (scripts/shader_spirv.py + scripts/clean_glsl.py, the Forward
	// pass, with and without _ISEYES_ON; vertex inputs: uv0, uv1, colour):
	//   - a face card: _MainTex (or _TalkSprite while talking) scaled about the centre, dithered by _Opacity and
	//     _VertexGhost1 (fading within ~1 m of the near plane), lit with a floor of 0.5;
	//   - eyes (_IsEyes, the float of the game's keyword, in step with it in every material): drawn from _MainTex's
	//     channels (white, lid line, pupil), mirrored for the right eye (vertex colour red), optionally spinning
	//     (_Spin), the pupil placed by _EyePosition (and the view direction with _ShaderEyeTracking), _BlushTex
	//     around it, the skin colour where there is no eye;
	//   - the game's fog on top (PeakQuestFog.hlsl, its far fog from 60 m)
	SubShader
	{
		Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
		LOD 200

		HLSLINCLUDE
		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

		CBUFFER_START(UnityPerMaterial)
			float4 _SkinColor;
			float2 _Scale;
			float2 _EyePosition;
			float _UseTalkSprites;
			float _BaseScale;
			float _SpecularPower;
			float _NoShadowSpec;
			float _AddSpecular;
			float _ShaderEyeTracking;
			float _PupilScale;
			float _Spin;
			float _Opacity;
			float _VertexGhost1;
			float _IsEyes;
		CBUFFER_END

		struct Attributes
		{
			float4 positionOS : POSITION;
			float3 normalOS : NORMAL;
			float2 uv : TEXCOORD0;
			float4 color : COLOR;
			UNITY_VERTEX_INPUT_INSTANCE_ID
		};

		struct Varyings
		{
			float4 positionCS : SV_POSITION;
			float3 positionWS : TEXCOORD0;
			float3 normalWS : TEXCOORD1;
			float3 uvDepth : TEXCOORD2;	// xy: uv0, z: eye depth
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
			output.uvDepth = float3(input.uv, -TransformWorldToView(output.positionWS).z);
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
			#include "PeakQuestFog.hlsl"

			TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
			TEXTURE2D(_TalkSprite); SAMPLER(sampler_TalkSprite);
			TEXTURE2D(_BlushTex); SAMPLER(sampler_BlushTex);

			static const float DitherBayer[64] = {
				1, 49, 13, 61, 4, 52, 16, 64, 33, 17, 45, 29, 36, 20, 48, 32, 9, 57, 5, 53, 12, 60, 8, 56, 41, 25, 37, 21, 44, 28, 40, 24,
				3, 51, 15, 63, 2, 50, 14, 62, 35, 19, 47, 31, 34, 18, 46, 30, 11, 59, 7, 55, 10, 58, 6, 54, 43, 27, 39, 23, 42, 26, 38, 22 };

			// 0..1 where x crosses edge, antialiased over a pixel
			float2 Edge(float2 x) { return saturate(x / (abs(ddx(x)) + abs(ddy(x)))); }

			half4 frag(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

				float3 positionWS = input.positionWS;
				float3 normalWS = normalize(input.normalWS);
				float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);
				float distance = length(_WorldSpaceCameraPos - positionWS);
				float2 uv = input.uvDepth.xy;
				float2 scale = _Scale * _BaseScale;

				float4 face = 0.0;
				float eye = 0.0;
				float coverage;
				float2 lid = 0.0;
				if (_IsEyes != 0)
				{
					// Mirrored for the other eye, optionally spinning
					float2 p = (float2(input.color.r >= 0.5 ? uv.x - 1.0 : -uv.x, uv.y) + float2(0.5, -0.5)) / scale;
					float s, c;
					sincos(_TimeParameters.x * -3.0, s, c);
					float2 eyeUV = lerp(p + 0.5, float2(dot(p, float2(c, s)), dot(p, float2(-s, c))) + 0.5, _Spin);
					float2 shape = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, eyeUV).xz;
					lid = Edge(shape.y - float2(0.5, 0.001));
					eye = saturate(shape.x + lid.y);
					coverage = saturate(eye + SAMPLE_TEXTURE2D(_BlushTex, sampler_BlushTex, p + float2(0.3, 0.8)).a);
				}
				else
				{
					float2 cardUV = (uv - 0.5) / scale + 0.5;
					face = _UseTalkSprites != 0 ? SAMPLE_TEXTURE2D(_TalkSprite, sampler_TalkSprite, cardUV) : SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, cardUV);
					coverage = face.a;
				}

				// Dithered opacity, a ghost near the near plane
				float ghost = 1.0 - 2.0 * (input.uvDepth.z - _ProjectionParams.y - 1.0);
				float opacity = saturate(lerp(coverage, ghost, _VertexGhost1) * _Opacity * 1.00001);
				uint2 pixel = uint2(input.positionCS.xy) & 7;
				clip(opacity >= DitherBayer[pixel.y * 8 + pixel.x] / 64.0 ? 0.5 : -0.5);

				// Light: the light volume, a toon-ramped sun with a fully rough highlight, at least 0.5
				Light light = GetMainLight(TransformWorldToShadowCoord(positionWS));
				float lightMax = max(max(light.color.r, light.color.g), light.color.b) + 1e-7;
				float3 lightTone = light.color / lightMax;
				float lit = min(Smooth01(dot(normalWS, light.direction) * 2.0), clamp(light.shadowAttenuation * light.distanceAttenuation, 0.01, 1.0));
				lit = max((Smooth01((lit - 0.45) * 10.0) + lit) * 0.5, 0.01);
				float spec = pow(INV_PI, _SpecularPower);
				float3 lighting = lightTone * lightTone * (spec * _AddSpecular + 0.5 + 0.5 * INV_PI) * lightMax * lit + spec * _NoShadowSpec
					+ saturate(LightVolume(positionWS + normalWS * 2.0).rgb);
				float3 lit05 = clamp(lighting, 0.5, 99999.0);

				float3 color;
				if (_IsEyes != 0)
				{
					// The pupil, placed by _EyePosition (and the view with eye tracking), and the eye's colours
					float2 q = (uv - 0.5) / scale + _EyePosition * 0.2 + 0.5;
					q = _ShaderEyeTracking != 0 ? q - viewDirWS.xy * 0.5 : q;
					float pupil = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, (q - 0.5) / _PupilScale + 0.5).y;
					float2 iris = Edge(float2(0.5, 0.2) - pupil);
					float3 eyeColor = iris.x * float3(0.1372851, 0.1588057, 0.1957845) + float3(0.0035527, 0.0038829, 0.0453938);
					eyeColor = lerp(eyeColor, float3(0.8176128, 0.675917, 0.4408357), iris.y);
					eyeColor = lerp(eyeColor, lid.x * 4.5947938, lid.y);
					color = lerp(lighting * _SkinColor.rgb * 0.6, lit05 * eyeColor, eye);
				}
				else
				{
					color = face.rgb * lit05;
				}

				float3 fogColor;
				float fogAmount;
				GameFog(positionWS, normalWS, viewDirWS, distance, lightTone, fogColor, fogAmount, 60.0);
				return half4(lerp(color, fogColor, fogAmount), 1.0);
			}
			ENDHLSL
		}
	}
	FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
