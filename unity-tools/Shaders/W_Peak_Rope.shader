Shader "W/Peak_Rope" {
	Properties {
		_AddSpecular ("Add Specular", Float) = 0
		_BaseTexture ("Base Texture", 2D) = "white" {}
		_Interactable ("_Interactable", Float) = 0
		[Toggle( _INTERACTABLE_ON )] _INTERACTABLE ("INTERACTABLE", Float) = 0
		_BaseMetallic ("Base Metallic", Range(0, 1)) = 0
		_ViewDirBlend ("View Dir Blend", Float) = 0
		[Toggle] _UseUV2 ("Use UV 2", Float) = 1
		[Header(MAIN SHADER)] [Header(.)] [HDR] _Tint ("Tint", Color) = (1,1,1,1)
		_HueStr2 ("Cavity Map Hue Shift", Float) = 0
		_HueStr1 ("HueStr", Range(0, 1)) = 1
		_HueShifts1 ("HueShifts", Vector) = (0,0,0,0)
		[Header(BASE)] [Header(.)] [HDR] _BaseColor ("BaseColor", Color) = (1,1,1,0)
		_BaseSmooth ("BaseSmooth", Range(0, 1)) = 0
		[Header(1)] [Header(.)] [HDR] _Color1 ("Color1", Color) = (1,1,1,0)
		_Smooth1 ("Smooth1", Range(0, 1)) = 0
		[SingleLineTexture] _Texture1 ("Texture1", 2D) = "white" {}
		[Toggle] _Triplanar1On ("Triplanar 1 On", Float) = 0
		[Toggle] _TopDown1On ("Top Down 1 On", Float) = 0
		_UV1 ("UV1", Float) = 1
		[Toggle] _Flip1 ("Flip 1", Float) = 0
		[RemapSliders] _Remap1 ("Remap1", Vector) = (0,1,0,0)
		_MoveAmount1 ("MoveAmount1", Vector) = (0,0,0,0)
		[Header(2)] [Header(.)] [HDR] _Color21 ("Color2", Color) = (1,1,1,0)
		_Smooth2 ("Smooth2", Range(0, 1)) = 0
		[SingleLineTexture] _Texture2 ("Texture2", 2D) = "white" {}
		[Toggle] _Triplanar2On ("Triplanar 2 On", Float) = 0
		[Toggle] _TopDown2On ("Top Down 2 On", Float) = 0
		_UV2 ("UV2", Float) = 1
		[Toggle] _Flip2 ("Flip 2", Float) = 0
		[RemapSliders] _Remap2 ("Remap2", Vector) = (0,1,0,0)
		_MoveAmount2 ("MoveAmount2", Vector) = (0,0,0,0)
		[Header(3)] [Header(.)] [HDR] _Color3 ("Color3", Color) = (1,1,1,0)
		_Smooth3 ("Smooth3", Range(0, 1)) = 0
		[SingleLineTexture] _Texture3 ("Texture3", 2D) = "white" {}
		[Toggle] _Triplanar3On ("Triplanar 3 On", Float) = 0
		[Toggle] _TopDown3On ("Top Down 3 On", Float) = 0
		_UV3 ("UV3", Float) = 1
		[Toggle] _Flip3 ("Flip 3", Float) = 0
		[RemapSliders] _Remap3 ("Remap3", Vector) = (0,1,0,0)
		_MoveAmount3 ("MoveAmount3", Vector) = (0,0,0,0)
		_RopeBreaks ("Rope Breaks", 2D) = "black" {}
		_BrokenRopeColor ("Broken Rope Color", Color) = (0,0,0,0)
		_RopeBreakAmount ("Rope Break Amount", Range(0, 1)) = 0
		[RemapSliders] _BreaksSmoothstep ("Breaks Smoothstep", Vector) = (0,0,0,0)
		[Header(SHAKE)] [Header(.)] _RopeJitter ("Rope Jitter", 2D) = "black" {}
		_JitterScale ("Jitter Scale", Float) = 0
		_JitterAmount ("Jitter Amount", Float) = 0
		_JitterDirection ("Jitter Direction", Vector) = (0,0,0,0)
		_JitterSpeed ("Jitter Speed", Float) = 0
		[Toggle( _INVERT_ON )] _Invert ("Invert", Float) = 0
		_VertexColorAmount ("Vertex Color Amount", Range(0, 1)) = 1
		_RopeCutoff ("Rope Cutoff", Range(0, 1)) = 1
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}
		[HideInInspector] _AlphaClip ("__clip", Float) = 0
		[HideInInspector] _PeakQuest ("PeakQuest", Float) = 1
	}

	// PEAK's W/Peak_Rope rewritten for the Quest with stereo support (single pass instanced / multiview), from the game's
	// compiled Vulkan program (scripts/shader_spirv.py + scripts/clean_glsl.py, the Forward pass; vertex inputs: uv1,
	// uv0, uv2, colour): W/Peak_Standard's layers and lighting without the highlight's power; uv1.y runs along the rope:
	// it is cut off at _RopeCutoff, shakes along _JitterDirection (_RopeJitter), bulges and darkens where it frays
	// (_RopeBreaks, _RopeBreakAmount, _BrokenRopeColor); _INVERT_ON (a branch on the _Invert float, in step with it in
	// every material) inverts the colour
	SubShader
	{
		Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
		LOD 200

		HLSLINCLUDE
		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

		CBUFFER_START(UnityPerMaterial)
			float4 _BaseColor;
			float4 _Tint;
			float4 _Color1;
			float4 _Color21;
			float4 _Color3;
			float4 _HueShifts1;
			float4 _BaseTexture_ST;
			float2 _MoveAmount1;
			float2 _MoveAmount2;
			float2 _MoveAmount3;
			float2 _Remap1;
			float2 _Remap2;
			float2 _Remap3;
			float _AddSpecular;
			float _Interactable;
			float _BaseMetallic;
			float _ViewDirBlend;
			float _UseUV2;
			float _HueStr1;
			float _HueStr2;
			float _BaseSmooth;
			float _Smooth1;
			float _Smooth2;
			float _Smooth3;
			float _UV1;
			float _UV2;
			float _UV3;
			float _Flip1;
			float _Flip2;
			float _Flip3;
			float _Triplanar1On;
			float _Triplanar2On;
			float _Triplanar3On;
			float _TopDown1On;
			float _TopDown2On;
			float _TopDown3On;
			float _VertexColorAmount;
			float4 _RopeBreaks_ST;
			float4 _BrokenRopeColor;
			float4 _JitterDirection;
			float2 _BreaksSmoothstep;
			float _RopeBreakAmount;
			float _JitterScale;
			float _JitterAmount;
			float _JitterSpeed;
			float _Invert;
			float _RopeCutoff;
		CBUFFER_END

		TEXTURE2D(_RopeBreaks); SAMPLER(sampler_RopeBreaks);
		TEXTURE2D(_RopeJitter); SAMPLER(sampler_RopeJitter);

		// The rope's mesh: shaking along _JitterDirection, bulging out where it frays
		float3 RopePositionOS(float3 positionOS, float3 normalOS, float along)
		{
			float t = along * _RopeBreaks_ST.y + _RopeBreaks_ST.w;
			float jitter = (SAMPLE_TEXTURE2D_LOD(_RopeJitter, sampler_RopeJitter, (_TimeParameters.x * _JitterSpeed + t).xx, 0).r * 2.0 - 1.0) * _JitterAmount;
			float3 offset = jitter * _JitterDirection.xyz * _JitterScale * smoothstep(0.0, 1.0, saturate(t));
			float frayed = SAMPLE_TEXTURE2D_LOD(_RopeBreaks, sampler_RopeBreaks, t.xx, 0).r;
			frayed = smoothstep(0.0, 1.0, saturate((frayed - _BreaksSmoothstep.x) / (_BreaksSmoothstep.y - _BreaksSmoothstep.x)));
			return positionOS + offset - frayed * normalOS * _RopeBreakAmount * 0.05;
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

			TEXTURE2D(_BaseTexture); SAMPLER(sampler_BaseTexture);
			TEXTURE2D(_Texture1); SAMPLER(sampler_Texture1);
			TEXTURE2D(_Texture2); SAMPLER(sampler_Texture2);
			TEXTURE2D(_Texture3); SAMPLER(sampler_Texture3);

			// The game's light volume (LightVolume / CompressableLightMap set these globally)
			TEXTURE3D(_LightMap); SAMPLER(sampler_LightMap);
			float3 _GridOffset;
			float3 _GridRes;
			float _RaySpacing;
			float _AmbienceStrength;
			float _AmbienceMin;

			struct Attributes
			{
				float4 positionOS : POSITION;
				float3 normalOS : NORMAL;
				float2 uv0 : TEXCOORD0;
				float2 uv1 : TEXCOORD1;
				float4 color : COLOR;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				float3 positionWS : TEXCOORD0;
				float3 normalWS : TEXCOORD1;
				float4 uv : TEXCOORD2;	// xy: uv0, zw: uv1
				float4 color : COLOR;
				UNITY_VERTEX_OUTPUT_STEREO
			};

			Varyings vert(Attributes input)
			{
				Varyings output = (Varyings)0;
				UNITY_SETUP_INSTANCE_ID(input);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
				output.positionWS = TransformObjectToWorld(RopePositionOS(input.positionOS.xyz, input.normalOS, input.uv1.y));
				output.positionCS = TransformWorldToHClip(output.positionWS);
				output.normalWS = TransformObjectToWorldNormal(input.normalOS);
				output.uv = float4(input.uv0, input.uv1);
				output.color = input.color;
				return output;
			}

			// A layer's mask: the texture's red, flipped, remapped and smoothed, times the layer colour's alpha
			float LayerMask(TEXTURE2D_PARAM(tex, samp), float2 uv, float2 move, float flip, float2 remap, float alpha)
			{
				float m = SAMPLE_TEXTURE2D(tex, samp, uv + _TimeParameters.x * move).r;
				m = flip != 0 ? 1.0 - m : m;
				return smoothstep(0.0, 1.0, saturate((m - remap.x) / (remap.y - remap.x))) * alpha;
			}

			float3 HueShift(float3 rgb, float shift)
			{
				float3 hsv = RgbToHsv(rgb);
				hsv.x += shift;
				return HsvToRgb(float3(frac(hsv.x), hsv.y, hsv.z));
			}

			half4 frag(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

				clip(input.uv.w - (1.0 - _RopeCutoff));
				float4 baseTex = SAMPLE_TEXTURE2D(_BaseTexture, sampler_BaseTexture, input.uv.xy * _BaseTexture_ST.xy + _BaseTexture_ST.zw);

				float3 positionWS = input.positionWS;
				float3 normalWS = normalize(input.normalWS);
				float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);

				// Layers: triplanar, mesh or top-down UVs, all offset by the view angle
				float viewShift = (1.0 - saturate(pow(1.0 - dot(normalWS, viewDirWS), 5.0))) * _ViewDirBlend;
				float3 world = positionWS * 0.1;
				float2 triUV = abs(normalWS.x) >= abs(normalWS.z) ? world.zy : world.xy;
				triUV = (abs(normalWS.y) >= 0.7 ? world.xz : triUV) + viewShift;
				float2 meshUV = (_UseUV2 != 0 ? input.uv.zw : input.uv.xy) + viewShift;
				float2 topUV = positionWS.xz + viewShift;
				float a1 = LayerMask(TEXTURE2D_ARGS(_Texture1, sampler_Texture1), (_TopDown1On != 0 ? topUV : (_Triplanar1On != 0 ? triUV : meshUV)) * _UV1, _MoveAmount1, _Flip1, _Remap1, _Color1.a);
				float a2 = LayerMask(TEXTURE2D_ARGS(_Texture2, sampler_Texture2), (_TopDown2On != 0 ? topUV : (_Triplanar2On != 0 ? triUV : meshUV)) * _UV2, _MoveAmount2, _Flip2, _Remap2, _Color21.a);
				float a3 = LayerMask(TEXTURE2D_ARGS(_Texture3, sampler_Texture3), (_TopDown3On != 0 ? topUV : (_Triplanar3On != 0 ? triUV : meshUV)) * _UV3, _MoveAmount3, _Flip3, _Remap3, _Color3.a);

				// The light volume: ambient light (rgb) and occlusion (a)
				float3 gridPos = ((positionWS + normalWS * 2.0 - _GridOffset) / _RaySpacing + 0.5) / _GridRes;
				float4 volume = SAMPLE_TEXTURE3D(_LightMap, sampler_LightMap, gridPos) * _AmbienceStrength;
				volume = volume * (1.0 - _AmbienceMin) + _AmbienceMin;
				float cavity = 1.0 - smoothstep(0.0, 1.0, saturate(volume.a * 2.5));

				float3 albedo = lerp(lerp(lerp(baseTex.rgb * _BaseColor.rgb, _Color1.rgb, a1), _Color21.rgb, a2), _Color3.rgb, a3) * _Tint.rgb;
				albedo = lerp(albedo, HueShift(albedo, a1 * _HueShifts1.x + a2 * _HueShifts1.y + a3 * _HueShifts1.z + cavity * _HueStr2), _HueStr1);

				float smooth = lerp(lerp(lerp(_BaseSmooth, _Smooth1, a1), _Smooth2, a2), _Smooth3, a3);
				float rough = 1.0 - smooth;

				float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
				Light light = GetMainLight(shadowCoord);
				float3 lightDir = light.direction;
				float atten = clamp(light.shadowAttenuation * light.distanceAttenuation, 0.01, 1.0);
				float lightMax = max(max(light.color.r, light.color.g), light.color.b) + 1e-7;
				float3 lightTone = light.color / lightMax;

				// Toon ramp of the main light, blended with its shadow
				float lit = min(smoothstep(0.0, 1.0, saturate(dot(normalWS, lightDir) * 2.0)), atten);
				lit = max((smoothstep(0.0, 1.0, saturate((lit - 0.45) * 10.0)) + lit) * 0.5, 0.01);

				// GGX
				float NdotH = saturate(dot(normalWS, normalize(lightDir + viewDirWS)));
				float r2 = clamp(rough * rough, 0.001, 1.0);
				float d = (r2 - 1.0) * NdotH * NdotH + 1.0;
				float D = r2 / (d * d * PI);
				float nonMetal = 1.0 - _BaseMetallic;
				float diffuse = saturate(D * (1.0 - nonMetal * 0.5) + nonMetal * 0.5) + D * _AddSpecular;

				float3 color = (diffuse * lightTone * lightTone * lightMax * lit + volume.rgb) * albedo;
				color *= lerp(1.0, input.color.rgb, _VertexColorAmount);
				color *= baseTex.rgb;
				color = _Invert != 0 ? 0.5 - color * 2.0 : color;
				float frayed = SAMPLE_TEXTURE2D(_RopeBreaks, sampler_RopeBreaks, (input.uv.w * _RopeBreaks_ST.y + _RopeBreaks_ST.w).xx).r;
				return half4(color * saturate(1.0 - frayed * baseTex.r + _BrokenRopeColor.rgb), 1.0);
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
