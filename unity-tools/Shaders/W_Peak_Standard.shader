Shader "W/Peak_Standard" {
	Properties {
		[Toggle] _UseAlpha ("UseAlpha", Float) = 0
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
		_VertexColorAmount ("Vertex Color Amount", Range(0, 1)) = 1
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}
		[HideInInspector] _AlphaClip ("__clip", Float) = 0
		[HideInInspector] _PeakQuest ("PeakQuest", Float) = 1
	}

	// PEAK's W/Peak_Standard rewritten for the Quest with stereo support (single pass instanced / multiview), from the
	// game's compiled Vulkan program (scripts/shader_spirv.py + scripts/annotate_glsl.py, the Forward pass):
	//   - albedo: base colour/texture, three layers masked by a texture's red (remapped with a smoothstep, optionally
	//     flipped, from mesh UVs, world triplanar UVs or top-down world UVs, scrolled over time), hue shifted in HSV
	//     by the layers, the light volume's alpha ("cavity") and _HueStr1/2, then tinted;
	//   - ambient from the game's baked light volume (_LightMap, a 3D texture over the level, set globally);
	//   - the main light: a toon ramp from N.L mixed with its shadow, a GGX highlight (_SpecularPower, _AddSpecular,
	//     _NoShadowSpec), vertex colour;
	//   (the original's screen-space rim from the depth texture is left out: see the fragment program)
	SubShader
	{
		Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
		LOD 200

		HLSLINCLUDE
		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

		CBUFFER_START(UnityPerMaterial)
			float4 _BaseColor;
			float4 _HueShifts1;
			float4 _Tint;
			float4 _Color21;
			float4 _Color3;
			float4 _BaseTexture_ST;
			float4 _Color1;
			float2 _MoveAmount3;
			float2 _Remap1;
			float2 _Remap3;
			float2 _MoveAmount2;
			float2 _MoveAmount1;
			float2 _Remap2;
			float _HueStr2;
			float _HueStr1;
			float _BaseSmooth;
			float _Smooth2;
			float _BaseTexAmount;
			float _Smooth3;
			float _SpecularPower;
			float _NoShadowSpec;
			float _AddSpecular;
			float _BaseMetallic;
			float _VertexColorAmount;
			float _Smooth1;
			float _Flip1;
			float _TopDown3On;
			float _Triplanar3On;
			float _Flip3;
			float _Interactable;
			float _UV2;
			float _Triplanar2On;
			float _TopDown2On;
			float _Flip2;
			float _Mask1;
			float _UV1;
			float _UseUV2;
			float _ViewDirBlend;
			float _Triplanar1On;
			float _TopDown1On;
			float _UV3;
			float _UseAlpha;
		CBUFFER_END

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
		float PQ_Debug;

		float BaseAlpha(float2 uv)
		{
			return _UseAlpha != 0 ? SAMPLE_TEXTURE2D(_BaseTexture, sampler_BaseTexture, uv * _BaseTexture_ST.xy + _BaseTexture_ST.zw).a : 1.0;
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

			struct Attributes
			{
				float4 positionOS : POSITION;
				float3 normalOS : NORMAL;
				float2 uv0 : TEXCOORD0;
				float2 uv1 : TEXCOORD1;
				float4 color : COLOR;
				UNITY_VERTEX_INPUT_INSTANCE_ID
			};

			// PeakQuest: centroid (04.11). Under MSAA a pixel on a triangle's edge is shaded at its centre even when
			// only some of its samples are covered, so the attributes are extrapolated past the triangle: on thin things
			// at a middle distance (the palms' trunks, the chess pieces, the grilles), whose pixels are nearly all edge
			// pixels, the layers, the hue shift and the vertex colour ran out of range into black and green blocks that
			// flickered with every millimetre of head motion, differently in each eye. Centroid keeps them inside
			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				centroid float3 positionWS : TEXCOORD0;
				centroid float3 normalWS : TEXCOORD1;
				centroid float4 uv : TEXCOORD2;	// xy: uv0, zw: uv1
				centroid float4 color : COLOR;
				UNITY_VERTEX_OUTPUT_STEREO
			};

			Varyings vert(Attributes input)
			{
				Varyings output = (Varyings)0;
				UNITY_SETUP_INSTANCE_ID(input);
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
				VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
				output.positionCS = position.positionCS;
				output.positionWS = position.positionWS;
				output.normalWS = TransformObjectToWorldNormal(input.normalOS);
				output.uv = float4(input.uv0, input.uv1);
				output.color = input.color;
				return output;
			}

			// A layer's mask: the texture's red, flipped, remapped and smoothed, times the layer colour's alpha
			float LayerMask(TEXTURE2D_PARAM(tex, samp), float2 meshUV, float2 triUV, float2 topUV, float topDown,
				float triplanar, float scale, float2 move, float flip, float2 remap, float alpha)
			{
				float2 uv = topDown != 0 ? topUV : (triplanar != 0 ? triUV : meshUV);
				uv = uv * scale + _TimeParameters.x * move;
				float m = SAMPLE_TEXTURE2D(tex, samp, uv).r;
				m = flip != 0 ? 1.0 - m : m;
				return smoothstep(0.0, 1.0, saturate((m - remap.x) / (remap.y - remap.x))) * alpha;
			}

			// 1 where x is NaN or infinite, from its bits (a compiler may fold isnan() away)
			float IsNaNBits(float x)
			{
				return (asuint(x) & 0x7fffffff) >= 0x7f800000 ? 1.0 : 0.0;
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

				float2 baseUV = input.uv.xy * _BaseTexture_ST.xy + _BaseTexture_ST.zw;
				float4 baseTex = SAMPLE_TEXTURE2D(_BaseTexture, sampler_BaseTexture, baseUV);
				float alpha = _UseAlpha != 0 ? baseTex.a : 1.0;
				clip(alpha - 0.5);

				float3 positionWS = input.positionWS;
				float3 normalWS = normalize(input.normalWS);
				float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);

				// Triplanar UVs (the dominant axis picks the plane), mesh UVs, top-down UVs; all offset by the view angle
				float3 world = positionWS * 0.1;
				float2 triUV = abs(normalWS.x) >= abs(normalWS.z) ? world.zy : world.xy;
				triUV = abs(normalWS.y) >= 0.7 ? world.xz : triUV;
				// (multiplied out as the game's program has it: pow() of a negative base is NaN)
				float rim = 1.0 - dot(normalWS, viewDirWS);
				float fresnel = 1.0 - saturate(rim * rim * rim * rim * rim);
				float viewShift = fresnel * _ViewDirBlend;
				triUV += viewShift;
				float2 meshUV = (_UseUV2 != 0 ? input.uv.zw : input.uv.xy) + viewShift;
				float2 topUV = positionWS.xz + viewShift;

				float a2 = LayerMask(TEXTURE2D_ARGS(_Texture2, sampler_Texture2), meshUV, triUV, topUV, _TopDown2On,
					_Triplanar2On, _UV2, _MoveAmount2, _Flip2, _Remap2, _Color21.a);
				float a1 = LayerMask(TEXTURE2D_ARGS(_Texture1, sampler_Texture1), meshUV, triUV, topUV, _TopDown1On,
					_Triplanar1On, _UV1, _MoveAmount1, _Flip1, _Remap1, _Color1.a);
				a2 = _Mask1 != 0 ? a2 * a1 : a2;
				float a3 = LayerMask(TEXTURE2D_ARGS(_Texture3, sampler_Texture3), meshUV, triUV, topUV, _TopDown3On,
					_Triplanar3On, _UV3, _MoveAmount3, _Flip3, _Remap3, _Color3.a);

				// The light volume: ambient light (rgb) and occlusion (a)
				float3 gridPos = ((positionWS + normalWS * 2.0 - _GridOffset) / _RaySpacing + 0.5) / _GridRes;
				float4 volume = SAMPLE_TEXTURE3D(_LightMap, sampler_LightMap, gridPos).argb * _AmbienceStrength;
				volume = volume * (1.0 - _AmbienceMin) + _AmbienceMin;
				float cavity = 1.0 - smoothstep(0.0, 1.0, saturate(volume.x * 2.5));

				float hue = a1 * _HueShifts1.x + a2 * _HueShifts1.y + a3 * _HueShifts1.z + cavity * _HueStr2;
				float3 albedo = lerp(_BaseColor.rgb, baseTex.rgb * _BaseColor.rgb, _BaseTexAmount);
				albedo = lerp(albedo, _Color1.rgb, a1);
				albedo = lerp(albedo, _Color21.rgb, a2);
				albedo = lerp(albedo, _Color3.rgb, a3);
				albedo *= _Tint.rgb;
				float3 unshifted = albedo;
				albedo = lerp(albedo, HueShift(albedo, hue), _HueStr1);

				float smooth = lerp(lerp(lerp(_BaseSmooth, _Smooth1, a1), _Smooth2, a2), _Smooth3, a3);
				float rough = 1.0 - smooth;

				float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
				Light light = GetMainLight(shadowCoord);
				float3 lightDir = light.direction;
				float atten = light.shadowAttenuation * light.distanceAttenuation;

				// The original adds a screen-space rim from _CameraDepthTexture (lit where the scene a few pixels towards
				// the light is further away). Dropped: in multi-pass VR the depth texture during the opaque pass is another
				// eye's or the previous frame's, and distant walls flickered in the left eye; it is barely visible in a
				// headset and costs two depth reads a pixel
				float NdotL = dot(normalWS, lightDir);

				// Toon ramp of the main light, blended with its shadow
				float ramp = smoothstep(0.0, 1.0, saturate(NdotL * 2.0));
				float lit = min(clamp(atten, 0.01, 1.0), ramp);
				lit = max((smoothstep(0.0, 1.0, saturate((lit - 0.45) * 10.0)) + lit) * 0.5, 0.01);

				// GGX highlight
				float3 halfDir = normalize(lightDir + viewDirWS);
				float NdotH = saturate(dot(normalWS, halfDir));
				float r2 = clamp(rough * rough, 0.001, 1.0);
				float d = (r2 - 1.0) * NdotH * NdotH + 1.0;
				float D = r2 / (d * d * PI);
				float nonMetal = 1.0 - _BaseMetallic;
				float diffuse = saturate(D * (1.0 - nonMetal * 0.5) + nonMetal * 0.5);
				float spec = pow(max(D, 1e-6), _SpecularPower);
				diffuse += spec * _AddSpecular;

				// (the sun's colour squared over its brightest channel, as the game's program has it)
				float lightMax = max(max(light.color.r, light.color.g), light.color.b) + 1e-7;
				float3 lightTone = light.color / lightMax;
				float3 color = diffuse * lightTone * lightTone * lightMax * lit + spec * _NoShadowSpec + volume.yzw;
				color *= albedo;
				color *= lerp(1.0, input.color.rgb, _VertexColorAmount);
				color *= baseTex.rgb;
				if (PQ_Debug > 0.5)
				{
					int view = (int)PQ_Debug;
					if (view == 1) color = albedo;
					else if (view == 2) color = baseTex.rgb;
					else if (view == 3) color = volume.yzw;
					else if (view == 4) color = volume.xxx;
					else if (view == 5) color = input.color.rgb;
					else if (view == 6) color = float3(a1, a2, a3);
					else if (view == 7) color = _BaseColor.rgb;
					else if (view == 8) color = diffuse * lightTone * lightTone * lightMax * lit * 0.25;
					else if (view == 9) color = float3(_VertexColorAmount, _BaseTexAmount, _HueStr1);
					else if (view == 11) color = float3(frac(input.uv.xy), 0.0);
					else if (view == 12) color = unshifted;
					else if (view == 13) color = float3(IsNaNBits(a1), IsNaNBits(a2), IsNaNBits(a3));
					else if (view == 14) color = float3(IsNaNBits(hue), IsNaNBits(dot(unshifted, 1.0)), IsNaNBits(dot(albedo, 1.0)));
					else if (view == 15) color = _Color1.rgb;
					else if (view == 16) color = _Tint.rgb;
					else if (view == 17) color = float3(_UV1 / 1000.0, _UV3 / 100.0, _HueStr1);
					else if (view == 18) color = HueShift(unshifted, 0.0);
				}
				return half4(color, alpha);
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
				clip(BaseAlpha(input.uv) - 0.5);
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
				clip(BaseAlpha(input.uv) - 0.5);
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
				clip(BaseAlpha(input.uv) - 0.5);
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
