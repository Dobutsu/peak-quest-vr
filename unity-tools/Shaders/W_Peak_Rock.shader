Shader "W/Peak_Rock" {
	Properties {
		[HideInInspector] _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
		_VertexColorAmount ("Vertex Color Amount", Range(0, 1)) = 1
		_SpecularPower ("Specular Power", Float) = 1
		_AddSpecular ("Add Specular", Float) = 0
		_NoShadowSpec ("No Shadow Spec", Float) = 0
		_GlobalWorldScale ("Global World Scale", Float) = 1
		_TopHueStr ("Top HueStr", Range(0, 1)) = 1
		_CavityMapHueShift ("Cavity Map Hue Shift", Float) = 1
		[RemapSliders] _CavityMapHuetightness ("Cavity Map Hue tightness", Vector) = (0,1,0,0)
		_TopHueShifts ("Top HueShifts", Vector) = (0,0,0,0)
		_TopBaseSmooth ("Top BaseSmooth", Range(0, 1)) = 0
		[Header(1)] [Header(.)] [HDR] _TopColor1 ("Top Color1", Color) = (1,1,1,0)
		_TopSmooth1 ("Top Smooth1", Range(0, 1)) = 0
		[SingleLineTexture] _TopTex ("Top Tex", 2D) = "white" {}
		[Toggle] _TopTriplanar1On ("Top Triplanar 1 On", Float) = 1
		_TopUV1 ("Top UV1", Float) = 1
		[Toggle] _FlipTop1 ("Flip Top 1", Float) = 0
		[RemapSliders] _TopRemap1 ("Top Remap1", Vector) = (0,1,0,0)
		[Header(2)] [Header(.)] [HDR] _TopColor2 ("Top Color2", Color) = (1,1,1,0)
		_TopSmooth2 ("Top Smooth2", Range(0, 1)) = 0
		[SingleLineTexture] _TopTex2 ("Top Tex 2", 2D) = "white" {}
		_TopUV2 ("Top UV2", Float) = 1
		[Toggle] _TopTriplanar2On ("Top Triplanar 2 On", Float) = 1
		[Toggle] _Flip2 ("Flip Top 2", Float) = 0
		[RemapSliders] _TopRemap2 ("Top Remap2", Vector) = (0,1,0,0)
		_TopColor ("Top Color", Color) = (0.02118193,0.6415094,0.2101335,0)
		[Toggle] _DebugTopSurface ("Debug Top Surface", Float) = 0
		[Toggle] _UseLocalTopColor ("Use Local Top Color", Float) = 0
		[Toggle] _UVTopColor ("UV Top Color", Float) = 0
		_TopColorCavityFade ("Top Color Cavity Fade", Range(0, 1)) = 0
		_LocalTopDirection ("Local Top Direction", Vector) = (0,0,0,0)
		_TriplanarScale ("Triplanar Scale", Float) = 1
		_TopColorMaskTex ("Top Color Mask Tex", 2D) = "white" {}
		[RemapSliders] _TopColorRemap ("Top Color Remap", Vector) = (0,0,0,0)
		_TopColorAmount ("Top Color Amount", Float) = 1
		_TopColorTexInfuence ("Top Color Tex Infuence", Float) = 1
		[Header()] _TopColorTexScale ("Top Color Tex Scale", Float) = 1
		[Header(TOP COLOR SHADOW)] _TopColorShadowAmount ("Top Color Shadow Amount", Range(0, 1)) = 0
		[RemapSliders] _TopColorShadowSmoothstep ("Top Color Shadow Smoothstep", Vector) = (0,0,0,0)
		_HeightOffset ("Height Offset", Float) = 0
		_Metallic ("Metallic", Range(0, 1)) = 1
		_ViewDirBlend ("View Dir Blend", Float) = 0
		[Toggle] _UseUV2 ("Use UV 2", Float) = 1
		_BaseTexture ("Base Texture", 2D) = "white" {}
		_BaseTexAmount ("Base Tex Fade", Range(0, 1)) = 1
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
		[Toggle] _Mask1 ("Mask 1", Float) = 0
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
		[Toggle] _FlipCavityMap ("Flip Cavity Map", Float) = 0
		[RemapSliders] _CavityMapTightness ("Cavity Map Tightness", Vector) = (0,0,0,0)
		_SparkleAmount ("Sparkle Amount", Float) = 0
		[Header(Sparkle)] _SparkleTex ("Sparkle Tex", 2D) = "white" {}
		_SparkleSize ("Sparkle Size", Float) = 22
		[RemapSliders] _SparkleSmoothstep1 ("Sparkle Smoothstep", Vector) = (0,1,0,0)
		[RemapSliders] _SparkleRangeSmoothstep ("Sparkle Range Smoothstep", Vector) = (0,1,0,0)
		[RemapSliders] _CavityMapGlowSmoothstep ("Cavity Map Glow Smoothstep", Vector) = (0,0,0,0)
		[RemapSliders] _CavityMapGlowFresnelSmoothstep ("Cavity Map Glow Fresnel Smoothstep", Vector) = (0,1,0,0)
		[HDR] _CavityMapGlow ("Cavity Map Glow", Color) = (0,0,0,0)
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}
		[HideInInspector] _AlphaClip ("__clip", Float) = 0
		[HideInInspector] _PeakQuest ("PeakQuest", Float) = 1
	}

	// PEAK's W/Peak_Rock (the mountain's rock) rewritten for the Quest with stereo support (single pass instanced /
	// multiview), from the game's compiled Vulkan program (scripts/shader_spirv.py + scripts/clean_glsl.py, the Forward
	// pass; vertex inputs: uv0, uv1, uv2, colour):
	//   - albedo as W/Peak_Standard (base texture and colour, three layers from mesh, triplanar or top-down UVs with a
	//     view-angle offset, hue shift by the layers and the light volume's alpha), then a top colour on surfaces
	//     facing up (world up, or _LocalTopDirection in object space), masked by _TopColorMaskTex (with a parallax
	//     _HeightOffset), with its own two layers, hue shift, and a shadow in the cavities;
	//   - light: the light volume as ambient, a toon ramp from N.L with the shadow, GGX with _Metallic, vertex colour,
	//     a sun rim at grazing angles (RimFresnelIntensity, from 22 m), sparkles within 8 m (_SparkleTex) on the top
	//     colour, and a glow in the cavities (_CavityMapGlow);
	//   (the original also computes the game's height fog, gloom and wind fog, but shows them only with
	//   _DebugTopSurface (a debug view, off in every material): left out; so is its screen-space edge highlight from
	//   the depth texture, as in W/Peak_Standard)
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
			float4 _TopColor;
			float4 _TopColor1;
			float4 _TopColor2;
			float4 _TopHueShifts;
			float4 _CavityMapGlow;
			float3 _LocalTopDirection;
			float2 _MoveAmount1;
			float2 _MoveAmount2;
			float2 _MoveAmount3;
			float2 _Remap1;
			float2 _Remap2;
			float2 _Remap3;
			float2 _TopRemap1;
			float2 _TopRemap2;
			float2 _TopColorRemap;
			float2 _TopColorShadowSmoothstep;
			float2 _CavityMapHuetightness;
			float2 _CavityMapTightness;
			float2 _CavityMapGlowSmoothstep;
			float2 _CavityMapGlowFresnelSmoothstep;
			float2 _SparkleSmoothstep1;
			float2 _SparkleRangeSmoothstep;
			float _VertexColorAmount;
			float _SpecularPower;
			float _AddSpecular;
			float _NoShadowSpec;
			float _Metallic;
			float _GlobalWorldScale;
			float _TopHueStr;
			float _CavityMapHueShift;
			float _TopBaseSmooth;
			float _TopSmooth1;
			float _TopSmooth2;
			float _TopTriplanar1On;
			float _TopTriplanar2On;
			float _TopUV1;
			float _TopUV2;
			float _FlipTop1;
			float _DebugTopSurface;
			float _UseLocalTopColor;
			float _UVTopColor;
			float _TopColorCavityFade;
			float _TriplanarScale;
			float _TopColorAmount;
			float _TopColorTexInfuence;
			float _TopColorTexScale;
			float _TopColorShadowAmount;
			float _HeightOffset;
			float _ViewDirBlend;
			float _UseUV2;
			float _BaseTexAmount;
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
			float _Mask1;
			float _Triplanar1On;
			float _Triplanar2On;
			float _Triplanar3On;
			float _TopDown1On;
			float _TopDown2On;
			float _TopDown3On;
			float _FlipCavityMap;
			float _SparkleAmount;
			float _SparkleSize;
		CBUFFER_END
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
			TEXTURE2D(_TopTex); SAMPLER(sampler_TopTex);
			TEXTURE2D(_TopTex2); SAMPLER(sampler_TopTex2);
			TEXTURE2D(_TopColorMaskTex); SAMPLER(sampler_TopColorMaskTex);
			TEXTURE2D(_SparkleTex); SAMPLER(sampler_SparkleTex);

			// The game's light volume (LightVolume / CompressableLightMap set these globally) and the sun rim
			TEXTURE3D(_LightMap); SAMPLER(sampler_LightMap);
			float3 _GridOffset;
			float3 _GridRes;
			float _RaySpacing;
			float _AmbienceStrength;
			float _AmbienceMin;
			float RimFresnelIntensity;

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
				float3 normalOS : TEXCOORD3;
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
				output.uv = float4(input.uv0, input.uv1);
				output.color = input.color;
				return output;
			}

			float Remap(float x, float2 range) { return smoothstep(0.0, 1.0, saturate((x - range.x) / (range.y - range.x))); }

			// A layer's mask: the texture's red, flipped, remapped and smoothed, times the layer colour's alpha
			float LayerMask(TEXTURE2D_PARAM(tex, samp), float2 uv, float2 move, float flip, float2 remap, float alpha)
			{
				float m = SAMPLE_TEXTURE2D(tex, samp, uv + _TimeParameters.x * move).r;
				return Remap(flip != 0 ? 1.0 - m : m, remap) * alpha;
			}

			float3 HueShift(float3 rgb, float shift)
			{
				float3 hsv = RgbToHsv(rgb);
				hsv.x += shift;
				return HsvToRgb(float3(frac(hsv.x), hsv.y, hsv.z));
			}

			// World triplanar UVs: the dominant axis of the normal picks the plane
			float2 Triplanar(float3 p, float3 normalWS)
			{
				float2 uv = abs(normalWS.x) >= abs(normalWS.z) ? p.zy : p.xy;
				return abs(normalWS.y) >= 0.7 ? p.xz : uv;
			}

			half4 frag(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

				float3 positionWS = input.positionWS;
				float3 normalWS = normalize(input.normalWS);
				float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);
				float distance = length(_WorldSpaceCameraPos - positionWS);
				float NdotV = dot(normalWS, viewDirWS);

				// The light volume: ambient light (rgb) and occlusion (a)
				float3 gridPos = ((positionWS + normalWS * 2.0 - _GridOffset) / _RaySpacing + 0.5) / _GridRes;
				float4 volume = SAMPLE_TEXTURE3D(_LightMap, sampler_LightMap, gridPos) * _AmbienceStrength;
				volume = volume * (1.0 - _AmbienceMin) + _AmbienceMin;

				// Layers (UVs offset by the view angle)
				float viewShift = (1.0 - saturate(pow(1.0 - NdotV, 5.0))) * _ViewDirBlend;
				float2 triUV = Triplanar(positionWS * 0.1, normalWS) + viewShift;
				float2 meshUV = (_UseUV2 != 0 ? input.uv.zw : input.uv.xy) + viewShift;
				float2 topUV = positionWS.xz + viewShift;
				float2 uv1 = _TopDown1On != 0 ? topUV : (_Triplanar1On != 0 ? triUV : meshUV);
				float2 uv2 = _TopDown2On != 0 ? topUV : (_Triplanar2On != 0 ? triUV : meshUV);
				float2 uv3 = _TopDown3On != 0 ? topUV : (_Triplanar3On != 0 ? triUV : meshUV);
				float a1 = LayerMask(TEXTURE2D_ARGS(_Texture1, sampler_Texture1), uv1 * _UV1, _MoveAmount1, _Flip1, _Remap1, _Color1.a);
				float a2 = LayerMask(TEXTURE2D_ARGS(_Texture2, sampler_Texture2), uv2 * _UV2, _MoveAmount2, _Flip2, _Remap2, _Color21.a);
				a2 = _Mask1 != 0 ? a2 * a1 : a2;
				float a3 = LayerMask(TEXTURE2D_ARGS(_Texture3, sampler_Texture3), uv3 * _UV3, _MoveAmount3, _Flip3, _Remap3, _Color3.a);

				float3 baseTex = SAMPLE_TEXTURE2D(_BaseTexture, sampler_BaseTexture, input.uv.xy * _BaseTexture_ST.xy + _BaseTexture_ST.zw).rgb;
				float3 albedo = lerp(_BaseColor.rgb, baseTex * _BaseColor.rgb, _BaseTexAmount);
				albedo = lerp(lerp(lerp(albedo, _Color1.rgb, a1), _Color21.rgb, a2), _Color3.rgb, a3) * _Tint.rgb;
				float cavityHue = 1.0 - smoothstep(0.0, 1.0, saturate(volume.a * 2.5));
				albedo = lerp(albedo, HueShift(albedo, a1 * _HueShifts1.x + a2 * _HueShifts1.y + a3 * _HueShifts1.z + cavityHue * _HueStr2), _HueStr1);

				// The top colour and its two layers
				float2 worldTopUV = positionWS.xz * _GlobalWorldScale;
				float t2 = LayerMask(TEXTURE2D_ARGS(_TopTex2, sampler_TopTex2), (_TopTriplanar2On != 0 ? worldTopUV : input.uv.xy) * _TopUV2, 0.0, _Flip2, _TopRemap2, _TopColor2.a);
				float t1 = LayerMask(TEXTURE2D_ARGS(_TopTex, sampler_TopTex), (_TopTriplanar1On != 0 ? worldTopUV : input.uv.xy) * _TopUV1, 0.0, _FlipTop1, _TopRemap1, _TopColor1.a);
				float3 top = lerp(lerp(_TopColor.rgb, _TopColor1.rgb, t1), _TopColor2.rgb, t2) * _Tint.rgb;
				float topCavityHue = (1.0 - Remap(volume.a, _CavityMapHuetightness)) * _CavityMapHueShift;
				top = lerp(top, HueShift(top, t1 * _TopHueShifts.x + t2 * _TopHueShifts.y + topCavityHue), _TopHueStr);

				// Where the top colour goes: surfaces facing up (plus the mask texture, looked up with a parallax offset)
				float2 maskUV = (_UVTopColor != 0 ? input.uv.xy : Triplanar(positionWS * _TriplanarScale, normalWS)) * _TopColorTexScale;
				float topMaskTex = SAMPLE_TEXTURE2D(_TopColorMaskTex, sampler_TopColorMaskTex, maskUV).r;
				float topMaskShifted = SAMPLE_TEXTURE2D(_TopColorMaskTex, sampler_TopColorMaskTex, maskUV + viewDirWS.xz * _HeightOffset).r;
				float shadow = lerp(1.0, Remap(1.0 - normalWS.y + topMaskTex, _TopColorShadowSmoothstep), _TopColorShadowAmount);
				float up = _UseLocalTopColor != 0 ? dot(input.normalOS, normalize(_LocalTopDirection)) : normalWS.y;
				float topMask = Remap(topMaskShifted * _TopColorTexInfuence + up, _TopColorRemap) * _TopColorAmount;
				float cavity = Remap(saturate((volume.r + volume.g + volume.b) / 3.0), _CavityMapTightness);
				cavity = _FlipCavityMap != 0 ? cavity : 1.0 - cavity;
				topMask *= lerp(1.0, smoothstep(0.0, 1.0, saturate((cavity - 0.2) * 1.6666666)), _TopColorCavityFade);
				albedo = lerp(albedo * shadow, top, topMask);

				float smoothLayers = lerp(lerp(lerp(_BaseSmooth, _Smooth1, a1), _Smooth2, a2), _Smooth3, a3);
				float smoothTop = lerp(lerp(_TopBaseSmooth, _TopSmooth1, t1), _TopSmooth2, t2);
				float rough = 1.0 - lerp(smoothLayers, smoothTop, topMask);

				float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
				Light light = GetMainLight(shadowCoord);
				float3 lightDir = light.direction;
				float atten = clamp(light.shadowAttenuation * light.distanceAttenuation, 0.01, 1.0);
				float lightMax = max(max(light.color.r, light.color.g), light.color.b) + 1e-7;
				float3 lightTone = light.color / lightMax;
				float NdotL = dot(normalWS, lightDir);

				// Toon ramp of the main light, blended with its shadow
				float lit = min(smoothstep(0.0, 1.0, saturate(NdotL * 2.0)), atten);
				lit = max((smoothstep(0.0, 1.0, saturate((lit - 0.45) * 10.0)) + lit) * 0.5, 0.01);

				// GGX highlight
				float NdotH = saturate(dot(normalWS, normalize(lightDir + viewDirWS)));
				float r2 = clamp(rough * rough, 0.001, 1.0);
				float d = (r2 - 1.0) * NdotH * NdotH + 1.0;
				float D = r2 / (d * d * PI);
				float spec = pow(max(D, 1e-6), _SpecularPower);
				float nonMetal = 1.0 - _Metallic;
				float diffuse = saturate(D * (1.0 - nonMetal * 0.5) + nonMetal * 0.5) + spec * _AddSpecular;

				float3 color = albedo * (diffuse * lightTone * lightTone * lightMax * lit + spec * _NoShadowSpec + volume.rgb);
				color *= lerp(1.0, input.color.r, _VertexColorAmount);

				// The sun rim at grazing angles, from 22 m on
				float grazing = max(1.0 - NdotV, 1e-6);
				float3 rim = lightTone * min(pow(grazing, 22.0 * (smoothLayers * 0.8 + 0.2)) * 5.0, 1.0) * lightMax * RimFresnelIntensity;
				rim *= min(smoothstep(0.0, 1.0, saturate((distance - 22.0) / 33.0)), 1.0);
				color += albedo * rim * rim * rim;

				// Sparkles on the top colour, within 8 m, in a range of view angles
				float2 sparkleUV = Triplanar(positionWS * _SparkleSize, normalWS);
				float2 sparkleA = SAMPLE_TEXTURE2D(_SparkleTex, sampler_SparkleTex, sparkleUV).xw;
				float sparkleB = SAMPLE_TEXTURE2D(_SparkleTex, sampler_SparkleTex, sparkleUV + viewDirWS.y * 0.5).y * 2.0 - 1.0;
				float sparkle = Remap((2.0 * sparkleA.x * sparkleA.y - 1.0) * sparkleB, _SparkleSmoothstep1);
				sparkle *= Remap(NdotV, _SparkleRangeSmoothstep) * smoothstep(0.0, 1.0, saturate((8.0 - distance) / 5.0));
				color += sparkle * _SparkleAmount * topMask * lightTone;

				// Glow in the cavities, brighter on bright albedo facing away
				float cavityGlow = 1.0 - Remap(cavity * 0.1, _CavityMapGlowSmoothstep);
				float fresnel = 1.0 - min(pow(grazing, 1.09) * 1.43, 1.0);
				float glow = Remap((albedo.r + albedo.g + albedo.b) * fresnel / 3.0, _CavityMapGlowFresnelSmoothstep) * cavityGlow;
				color += glow * _CavityMapGlow.rgb * (NdotL * 0.5 + 0.5) * _CavityMapGlow.a;
				return half4(color, 1.0);
			}
			ENDHLSL
		}

		Pass
		{
			Name "ShadowCaster"
			Tags { "LightMode" = "ShadowCaster" }
			ZWrite On ZTest LEqual ColorMask 0

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
			#pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

			float3 _LightDirection;
			float3 _LightPosition;

			struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
			struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

			Varyings vert(Attributes input)
			{
				Varyings output;
				UNITY_SETUP_INSTANCE_ID(input);
				float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
				float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
			#if _CASTING_PUNCTUAL_LIGHT_SHADOW
				float3 lightDirectionWS = normalize(_LightPosition - positionWS);
			#else
				float3 lightDirectionWS = _LightDirection;
			#endif
				float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
				output.positionCS = ApplyShadowClamping(positionCS);
				output.uv = input.uv;
				return output;
			}

			half4 frag(Varyings input) : SV_Target
			{
				return 0;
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
			#pragma fragment frag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

			struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
			struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

			Varyings vert(Attributes input)
			{
				Varyings output = (Varyings)0;
				UNITY_SETUP_INSTANCE_ID(input);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
				output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
				output.uv = input.uv;
				return output;
			}

			half4 frag(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
				return input.positionCS.z;
			}
			ENDHLSL
		}

		Pass
		{
			Name "DepthNormals"
			Tags { "LightMode" = "DepthNormals" }
			ZWrite On

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

			struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
			struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };

			Varyings vert(Attributes input)
			{
				Varyings output = (Varyings)0;
				UNITY_SETUP_INSTANCE_ID(input);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
				output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
				output.normalWS = TransformObjectToWorldNormal(input.normalOS);
				output.uv = input.uv;
				return output;
			}

			half4 frag(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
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
