Shader "W/Peak_Glass" {
	Properties {
		_SpecularPower ("Specular Power", Float) = 1
		_AddSpecular ("Add Specular", Float) = 0
		_NoShadowSpec ("No Shadow Spec", Float) = 0
		_Interactable ("_Interactable", Float) = 0
		[Toggle( _INTERACTABLE_ON )] _INTERACTABLE ("INTERACTABLE", Float) = 0
		_BaseMetallic ("Base Metallic", Range(0, 1)) = 0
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
		_Opacity ("Opacity", Range(0, 1)) = 1
		_VertexGhost ("VertexGhost", Float) = 0
		_FresnelPower ("FresnelPower", Float) = 5
		_FresnelScale ("FresnelScale", Float) = 1
		_SphereFrenel ("SphereFrenel", Range(0, 1)) = 0
		_InnerGlowPower ("Inner Glow Power", Float) = 0
		_InnerGlowIntensity ("Inner Glow Intensity", Range(0, 1)) = 0
		_TransparencyDistortion ("Transparency Distortion", Float) = 0.1
		_MinTransparency ("Min Transparency", Range(0, 1)) = 0
		_MaxTransparency ("Max Transparency", Range(0, 1)) = 1
		_SpecularPower ("Specular Power", Float) = 0
		_SpecularIntensity ("Specular Intensity", Float) = 0
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}
		[HideInInspector] _PeakQuest ("PeakQuest", Float) = 1
	}

	// PEAK's W/Peak_Glass rewritten for the Quest with stereo support (single pass instanced / multiview), from the
	// game's compiled Vulkan program (scripts/shader_spirv.py + scripts/clean_glsl.py, the Forward pass). Transparent: the
	// opaque texture it refracts is the current eye's (URP copies it after the opaque pass, per eye in multi-pass).
	//   - colour: W/Peak_Standard's layers and hue shift tinting the refracted scene (offset by the view-space normal and
	//     smoothness), lightened towards the rim (a fresnel from the object's centre and the normal, _SphereFrenel,
	//     _InnerGlow*, _MinTransparency);
	//   - light: the light volume, the toon-ramped sun with GGX, a fresnel rim, a sun glint, a reflection highlight;
	//   - the game's fog on top (PeakQuestFog.hlsl), dimmed in space; opacity from the fresnel (_MaxTransparency),
	//     _Opacity, _VertexGhost (fades when the eye is within 1 m), the fog sphere
	SubShader
	{
		Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
		LOD 200
		Cull Off

		HLSLINCLUDE
		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

		CBUFFER_START(UnityPerMaterial)
			float4 _BaseColor;
			float4 _HueShifts1;
			float4 _Tint;
			float4 _Color1;
			float4 _Color21;
			float4 _Color3;
			float4 _BaseTexture_ST;
			float2 _MoveAmount1;
			float2 _MoveAmount2;
			float2 _MoveAmount3;
			float2 _Remap1;
			float2 _Remap2;
			float2 _Remap3;
			float _SpecularPower;
			float _AddSpecular;
			float _NoShadowSpec;
			float _Interactable;
			float _BaseMetallic;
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
			float _Opacity;
			float _VertexGhost;
			float _FresnelPower;
			float _FresnelScale;
			float _SphereFrenel;
			float _InnerGlowPower;
			float _InnerGlowIntensity;
			float _TransparencyDistortion;
			float _MinTransparency;
			float _MaxTransparency;
			float _SpecularIntensity;
		CBUFFER_END

		struct Attributes
		{
			float4 positionOS : POSITION;
			float3 normalOS : NORMAL;
			float2 uv0 : TEXCOORD0;
			float2 uv1 : TEXCOORD1;
			UNITY_VERTEX_INPUT_INSTANCE_ID
		};

		struct Varyings
		{
			float4 positionCS : SV_POSITION;
			float3 positionWS : TEXCOORD0;
			float3 normalWS : TEXCOORD1;
			float4 uv : TEXCOORD2;	// xy: uv0, zw: uv1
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
			output.uv = float4(input.uv0, input.uv1);
			return output;
		}
		ENDHLSL

		Pass
		{
			Name "Forward"
			Tags { "LightMode" = "UniversalForwardOnly" }
			Blend SrcAlpha OneMinusSrcAlpha, Zero Zero
			ZWrite Off

			HLSLPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
			#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
			#pragma multi_compile_fragment _ _SHADOWS_SOFT

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
			#include "PeakQuestFog.hlsl"
			#pragma multi_compile_fragment _ PEAKQUEST_DEPTH_FETCH PEAKQUEST_DEPTH_FETCH_MS
			#include "PeakQuestSceneDepth.hlsl"

			TEXTURE2D(_BaseTexture); SAMPLER(sampler_BaseTexture);
			TEXTURE2D(_Texture1); SAMPLER(sampler_Texture1);
			TEXTURE2D(_Texture2); SAMPLER(sampler_Texture2);
			TEXTURE2D(_Texture3); SAMPLER(sampler_Texture3);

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

			half4 fragScene(Varyings input, bool frontFace)
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

				float3 positionWS = input.positionWS;
				float3 normalWS = normalize(input.normalWS);
				float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);
				float3 toCamera = _WorldSpaceCameraPos - positionWS;
				float distance = length(toCamera);
				float NdotV = dot(normalWS, viewDirWS);

				// Layers: triplanar, mesh or top-down UVs, all offset by the view angle
				float viewShift = (1.0 - saturate(pow(1.0 - NdotV, 5.0))) * _ViewDirBlend;
				float3 world = positionWS * 0.1;
				float2 triUV = abs(normalWS.x) >= abs(normalWS.z) ? world.zy : world.xy;
				triUV = (abs(normalWS.y) >= 0.7 ? world.xz : triUV) + viewShift;
				float2 meshUV = (_UseUV2 != 0 ? input.uv.zw : input.uv.xy) + viewShift;
				float2 topUV = positionWS.xz + viewShift;
				float a2 = LayerMask(TEXTURE2D_ARGS(_Texture2, sampler_Texture2), (_TopDown2On != 0 ? topUV : (_Triplanar2On != 0 ? triUV : meshUV)) * _UV2, _MoveAmount2, _Flip2, _Remap2, _Color21.a);
				float a1 = LayerMask(TEXTURE2D_ARGS(_Texture1, sampler_Texture1), (_TopDown1On != 0 ? topUV : (_Triplanar1On != 0 ? triUV : meshUV)) * _UV1, _MoveAmount1, _Flip1, _Remap1, _Color1.a);
				a2 = _Mask1 != 0 ? a2 * a1 : a2;
				float a3 = LayerMask(TEXTURE2D_ARGS(_Texture3, sampler_Texture3), (_TopDown3On != 0 ? topUV : (_Triplanar3On != 0 ? triUV : meshUV)) * _UV3, _MoveAmount3, _Flip3, _Remap3, _Color3.a);

				float4 volume = LightVolume(positionWS + normalWS * 2.0);
				float3 baseTex = SAMPLE_TEXTURE2D(_BaseTexture, sampler_BaseTexture, input.uv.xy * _BaseTexture_ST.xy + _BaseTexture_ST.zw).rgb;
				float3 albedo = lerp(_BaseColor.rgb, baseTex * _BaseColor.rgb, _BaseTexAmount);
				albedo = lerp(lerp(lerp(albedo, _Color1.rgb, a1), _Color21.rgb, a2), _Color3.rgb, a3) * _Tint.rgb;
				float cavity = 1.0 - Smooth01(volume.a * 2.5);
				albedo = lerp(albedo, HueShift(albedo, a1 * _HueShifts1.x + a2 * _HueShifts1.y + a3 * _HueShifts1.z + cavity * _HueStr2), _HueStr1);
				float smooth = lerp(lerp(lerp(_BaseSmooth, _Smooth1, a1), _Smooth2, a2), _Smooth3, a3);

				// The scene behind, tinted, lightened towards the rim
				float2 normalVS = TransformWorldToViewDir(normalWS).xy;
				float2 refractUV = min(GetNormalizedScreenSpaceUV(input.positionCS) + (smooth + normalVS) * _TransparencyDistortion, 1.0 - _CameraOpaqueTexture_TexelSize.xy * 0.5);
				float3 refracted = saturate(albedo * (PEAKQUEST_SCENE_COLOR(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, refractUV) + 0.1698113));
				float3 sphereNormal = lerp(normalize(positionWS - GetObjectToWorldMatrix()._m03_m13_m23), normalWS, _SphereFrenel);
				float facing = saturate(dot(viewDirWS, sphereNormal));
				facing = frontFace ? facing : 1.0 - facing;
				float glow = saturate(pow(max(facing, 1e-6), _InnerGlowPower - volume.r + 1.0) * _InnerGlowIntensity);
				float3 color = albedo * lerp(refracted, 1.0, glow * (1.0 - _MinTransparency) + _MinTransparency);

				Light light = GetMainLight(TransformWorldToShadowCoord(positionWS));
				float3 lightDir = light.direction;
				float shadow = light.shadowAttenuation * light.distanceAttenuation;
				float lightMax = max(max(light.color.r, light.color.g), light.color.b) + 1e-7;
				float3 lightTone = light.color / lightMax;

				// Reflection highlight: the sun in the reflected view, plus the fresnel
				float grazing = max(1.0 - NdotV, 1e-6);
				float fresnel5 = saturate(pow(grazing, 5.0));
				float fresnel = saturate(pow(grazing, _FresnelPower) * _FresnelScale);
				float3 reflected = normalize(reflect(-viewDirWS, normalWS)) + smooth;
				float reflection = min(pow(saturate(dot(lightDir, reflected) + (frontFace ? fresnel5 : 1.0 - fresnel5)), _SpecularPower), 1.0);
				float3 highlight = (albedo * reflection * volume.rgb + smooth * reflection) * _SpecularIntensity * lightTone;

				// Toon-ramped sun with GGX
				float lit = min(Smooth01(dot(normalWS, lightDir) * 2.0), clamp(shadow, 0.01, 1.0));
				lit = max((Smooth01((lit - 0.45) * 10.0) + lit) * 0.5, 0.01);
				float rough = 1.0 - smooth;
				float NdotH = saturate(dot(normalWS, normalize(lightDir + viewDirWS)));
				float r2 = clamp(rough * rough, 0.001, 1.0);
				float d = (r2 - 1.0) * NdotH * NdotH + 1.0;
				float D = r2 / (d * d * PI);
				float spec = pow(max(D, 1e-6), _SpecularPower);
				float nonMetal = 1.0 - _BaseMetallic;
				float diffuse = saturate(D * (1.0 - nonMetal * 0.5) + nonMetal * 0.5) + spec * _AddSpecular;
				float3 lighting = diffuse * lightTone * lightTone * lightMax * lit + spec * _NoShadowSpec;
				float rim = frontFace ? fresnel : 1.0 - fresnel;
				lighting += rim + volume.rgb;

				// A sun glint seen through the glass
				float glint = pow(saturate(dot(-lightDir, smooth * 0.2 + viewDirWS)), 10.0);
				lighting += lightTone * glint * lightMax * shadow * smooth;
				color = color * lighting + highlight;

				float3 fogColor;
				float fogAmount;
				GameFog(positionWS, normalWS, viewDirWS, distance, lightTone, fogColor, fogAmount);
				color = lerp(color, fogColor, fogAmount) * (1.0 - _MainLightPosition.w);

				// Opacity: the fresnel, _Opacity, a ghost within 1 m of the eye, the fog sphere
				float ghost = lerp(1.0, Smooth01((length(toCamera.xz) - 1.0) * 5.0), _VertexGhost);
				float sphere = Smooth01((_FogSphereSize - length(positionWS - FogCenter) + 5.0) * 0.1) - 1.0;
				float cameraInside = _FogSphereSize - length(_WorldSpaceCameraPos - FogCenter);
				sphere = (Smooth01((cameraInside - 70.0) * -0.025) * sphere + 1.0) * Smooth01((cameraInside + 12.0) / 12.0) - 1.0;
				float alpha = lerp(rim, 1.0, _MaxTransparency) * (FogEnabled * sphere * Smooth01((distance - 5.0) / 8.0) + 1.0);
				return half4(color, ghost * alpha * _Opacity);
			}

			half4 frag(Varyings input, bool frontFace : SV_IsFrontFace) : SV_Target
			{
			#if defined(PEAKQUEST_ON_TILE)
				// No opaque copy on tile: the scene black, then white, and the blend's stand-in from the two
				PeakQuestSceneStandIn = 0.0;
				float4 out0 = fragScene(input, frontFace);
				PeakQuestSceneStandIn = 1.0;
				return PeakQuestFromTwo(out0, fragScene(input, frontFace));
			#else
				return fragScene(input, frontFace);
			#endif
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
				return input.positionCS.z;
			}
			ENDHLSL
		}
	}
	FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
