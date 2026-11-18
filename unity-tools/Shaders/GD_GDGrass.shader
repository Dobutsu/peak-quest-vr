Shader "GD/GDGrass" {
	Properties {
		_AddSpecular ("Add Specular", Float) = 0
		_GrassMask ("Grass Mask", 2D) = "white" {}
		_GlobalWorldScale ("Global World Scale", Float) = 1
		[Header(MAIN SHADER)] [Header(.)] [HDR] _Tint ("Tint", Color) = (1,1,1,1)
		_TopHueStr ("Top HueStr", Range(0, 1)) = 1
		_CavityMapHueShift ("Cavity Map Hue Shift", Float) = 1
		[RemapSliders] _CavityMapHuetightness ("Cavity Map Hue tightness", Vector) = (0,1,0,0)
		_TopHueShifts ("Top HueShifts", Vector) = (0,0,0,0)
		[Header(1)] [Header(.)] [HDR] _TopColor1 ("Top Color1", Color) = (1,1,1,0)
		[SingleLineTexture] _TopTex ("Top Tex", 2D) = "white" {}
		[Toggle] _TopTriplanar1On ("Top Triplanar 1 On", Float) = 1
		_TopUV1 ("Top UV1", Float) = 1
		[Toggle] _FlipTop1 ("Flip Top 1", Float) = 0
		[RemapSliders] _TopRemap1 ("Top Remap1", Vector) = (0,1,0,0)
		[Header(2)] [Header(.)] [HDR] _TopColor2 ("Top Color2", Color) = (1,1,1,0)
		[SingleLineTexture] _TopTex2 ("Top Tex 2", 2D) = "white" {}
		_TopUV2 ("Top UV2", Float) = 1
		[Toggle] _TopTriplanar2On ("Top Triplanar 2 On", Float) = 1
		[Toggle] _Flip2 ("Flip Top 2", Float) = 0
		[RemapSliders] _TopRemap2 ("Top Remap2", Vector) = (0,1,0,0)
		_TopColor ("Top Color", Color) = (0.02118193,0.6415094,0.2101335,0)
		_vvvvvr1 ("vvvvvr 1", Vector) = (0,0,10,0)
		_WindTexture ("Wind Texture", 2D) = "white" {}
		_VertexWindScale ("Vertex Wind Scale", Float) = 1
		_VertexWindSpeed ("Vertex Wind Speed", Float) = 1
		_VertexWindAmount ("Vertex Wind Amount", Vector) = (0,0,0,0)
		_UVWindSpeed ("UV Wind Speed", Vector) = (0,0,0,0)
		_UVWindAmount ("UV Wind Amount", Float) = 0
		_UVWIndScale ("UV WInd Scale", Float) = 0
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}
		[HideInInspector] _AlphaClip ("__clip", Float) = 0
		[HideInInspector] _PeakQuest ("PeakQuest", Float) = 1
	}

	// PEAK's GD/GDGrass rewritten for the Quest with stereo support (single pass instanced / multiview), from the game's
	// compiled Vulkan program (scripts/shader_spirv.py + scripts/clean_glsl.py, the Forward pass): grass cards swaying
	// in the wind (_WindTexture over world XY), cut out by _GrassMask's alpha (its UVs swayed too), coloured by the top
	// colour and its two layers (world UVs of the card's position along _vvvvvr1, or mesh UVs), hue shifted by the
	// layers and the light volume's alpha; lit by the light volume and the toon-ramped sun (no shadow pass, as the
	// original)
	SubShader
	{
		Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
		LOD 200
		Cull Off

		HLSLINCLUDE
		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

		CBUFFER_START(UnityPerMaterial)
			float4 _TopColor;
			float4 _TopColor1;
			float4 _TopColor2;
			float4 _TopHueShifts;
			float4 _Tint;
			float4 _VertexWindAmount;
			float3 _vvvvvr1;
			float2 _UVWindSpeed;
			float2 _TopRemap1;
			float2 _TopRemap2;
			float2 _CavityMapHuetightness;
			float _TopHueStr;
			float _CavityMapHueShift;
			float _TopUV1;
			float _TopUV2;
			float _TopTriplanar1On;
			float _TopTriplanar2On;
			float _FlipTop1;
			float _Flip2;
			float _GlobalWorldScale;
			float _AddSpecular;
			float _UVWIndScale;
			float _UVWindAmount;
			float _VertexWindScale;
			float _VertexWindSpeed;
		CBUFFER_END

		TEXTURE2D(_GrassMask); SAMPLER(sampler_GrassMask);
		TEXTURE2D(_WindTexture); SAMPLER(sampler_WindTexture);

		struct Attributes
		{
			float4 positionOS : POSITION;
			float3 normalOS : NORMAL;
			float2 uv : TEXCOORD0;
			UNITY_VERTEX_INPUT_INSTANCE_ID
		};

		struct Varyings
		{
			float4 positionCS : SV_POSITION;
			float3 positionWS : TEXCOORD0;
			float3 normalWS : TEXCOORD1;
			float2 uv : TEXCOORD2;
			UNITY_VERTEX_OUTPUT_STEREO
		};

		Varyings vert(Attributes input)
		{
			Varyings output = (Varyings)0;
			UNITY_SETUP_INSTANCE_ID(input);
			UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
			float2 windUV = TransformObjectToWorld(input.positionOS.xyz).xy * _VertexWindScale + _TimeParameters.x * _VertexWindSpeed;
			float wind = SAMPLE_TEXTURE2D_LOD(_WindTexture, sampler_WindTexture, windUV, 0).r * 2.0 - 1.0;
			output.positionWS = TransformObjectToWorld(input.positionOS.xyz + wind * _VertexWindAmount.xyz * input.uv.y);
			output.positionCS = TransformWorldToHClip(output.positionWS);
			output.normalWS = TransformObjectToWorldNormal(input.normalOS);
			output.uv = input.uv;
			return output;
		}

		// The blade's shape: _GrassMask's alpha, its UVs swayed by the wind towards the tip
		void GrassClip(Varyings input)
		{
			float wind = SAMPLE_TEXTURE2D(_WindTexture, sampler_WindTexture, input.positionWS.xy * _VertexWindScale + _TimeParameters.x * _VertexWindSpeed).r;
			float sway = SAMPLE_TEXTURE2D(_WindTexture, sampler_WindTexture, input.uv * _UVWIndScale + _TimeParameters.x * _UVWindSpeed).r * input.uv.y * _UVWindAmount;
			clip(SAMPLE_TEXTURE2D(_GrassMask, sampler_GrassMask, input.uv + sway * wind).a - 0.5);
		}
		ENDHLSL

		Pass
		{
			Name "Forward"
			Tags { "LightMode" = "UniversalForwardOnly" }

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
			#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
			#pragma multi_compile_fragment _ _SHADOWS_SOFT

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

			TEXTURE2D(_TopTex); SAMPLER(sampler_TopTex);
			TEXTURE2D(_TopTex2); SAMPLER(sampler_TopTex2);

			// The game's light volume (LightVolume / CompressableLightMap set these globally)
			TEXTURE3D(_LightMap); SAMPLER(sampler_LightMap);
			float3 _GridOffset;
			float3 _GridRes;
			float _RaySpacing;
			float _AmbienceStrength;
			float _AmbienceMin;

			float Remap(float x, float2 range) { return smoothstep(0.0, 1.0, saturate((x - range.x) / (range.y - range.x))); }

			float3 HueShift(float3 rgb, float shift)
			{
				float3 hsv = RgbToHsv(rgb);
				hsv.x += shift;
				return HsvToRgb(float3(frac(hsv.x), hsv.y, hsv.z));
			}

			half4 frag(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
				GrassClip(input);

				float3 normalWS = normalize(input.normalWS);

				// The top colour's layers: world UVs of the card's spot along _vvvvvr1, or mesh UVs
				float3 alongOS = lerp(-_vvvvvr1, _vvvvvr1, input.uv.x);
				float2 worldUV = TransformObjectToWorld(alongOS).xz * _GlobalWorldScale;
				float t1 = SAMPLE_TEXTURE2D(_TopTex, sampler_TopTex, _TopTriplanar1On != 0 ? worldUV * _TopUV1 : input.uv * _TopUV1).r;
				t1 = Remap(_FlipTop1 != 0 ? 1.0 - t1 : t1, _TopRemap1) * _TopColor1.a;
				float t2 = SAMPLE_TEXTURE2D(_TopTex2, sampler_TopTex2, _TopTriplanar2On != 0 ? worldUV * _TopUV2 : input.uv * _TopUV2).r;
				t2 = Remap(_Flip2 != 0 ? 1.0 - t2 : t2, _TopRemap2) * _TopColor2.a;

				float3 gridPos = ((input.positionWS + normalWS * 2.0 - _GridOffset) / _RaySpacing + 0.5) / _GridRes;
				float4 volume = SAMPLE_TEXTURE3D(_LightMap, sampler_LightMap, gridPos) * _AmbienceStrength * (1.0 - _AmbienceMin) + _AmbienceMin;

				float3 albedo = lerp(lerp(_TopColor.rgb, _TopColor1.rgb, t1), _TopColor2.rgb, t2) * _Tint.rgb;
				float hue = t1 * _TopHueShifts.x + t2 * _TopHueShifts.y + (1.0 - Remap(volume.a, _CavityMapHuetightness)) * _CavityMapHueShift;
				albedo = lerp(albedo, HueShift(albedo, hue), _TopHueStr);

				// Toon-ramped sun with its shadow (a fully rough highlight), the light volume as ambient
				Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
				float lit = min(smoothstep(0.0, 1.0, saturate(dot(normalWS, light.direction) * 2.0)), clamp(light.shadowAttenuation * light.distanceAttenuation, 0.01, 1.0));
				lit = max((smoothstep(0.0, 1.0, saturate((lit - 0.45) * 10.0)) + lit) * 0.5, 0.01);
				float lightMax = max(max(light.color.r, light.color.g), light.color.b) + 1e-7;
				float3 lightTone = light.color / lightMax;
				float3 lighting = lightTone * lightTone * (_AddSpecular * INV_PI + 0.5 + 0.5 * INV_PI) * lightMax * lit + volume.rgb;
				return half4(albedo * lighting, 1.0);
			}
			ENDHLSL
		}

		Pass
		{
			Name "DepthOnly"
			Tags { "LightMode" = "DepthOnly" }
			ZWrite On ColorMask R

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment depthFrag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

			half4 depthFrag(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
				GrassClip(input);
				return input.positionCS.z;
			}
			ENDHLSL
		}

		Pass
		{
			Name "DepthNormals"
			Tags { "LightMode" = "DepthNormalsOnly" }
			ZWrite On

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment depthFrag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

			half4 depthFrag(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
				GrassClip(input);
				return half4(normalize(input.normalWS), 0.0);
			}
			ENDHLSL
		}

		// Application SpaceWarp's motion vectors and depth (scripts/add_motion_pass.py, PeakQuestMotion.hlsl)
		Pass
		{
			Name "XRMotionVectors"
			Tags { "LightMode" = "XRMotionVectors" }
			ZWrite On
			ColorMask RGBA
			Stencil
			{
				WriteMask 1
				Ref 1
				Comp Always
				Pass Replace
			}

			HLSLPROGRAM
			#pragma vertex PeakQuestMotionVert
			#pragma fragment PeakQuestMotionFrag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
			#include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
			#include "PeakQuestMotion.hlsl"
			ENDHLSL
		}
	}
	FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
