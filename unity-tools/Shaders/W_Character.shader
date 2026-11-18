Shader "W/Character" {
	Properties {
		_SpecularPower ("Specular Power", Float) = 1
		_AddSpecular ("Add Specular", Float) = 0
		_NoShadowSpec ("No Shadow Spec", Float) = 0
		_Interactable ("_Interactable", Float) = 0
		[Toggle( _INTERACTABLE_ON )] _INTERACTABLE ("INTERACTABLE", Float) = 0
		[Toggle] _UseSkinTone ("Use Skin Tone", Float) = 0
		[ToggleUI] _UseRawVertexColor ("Use Raw Vertex Color", Float) = 0
		[Toggle] _UseTextureAlpha ("Use Texture Alpha", Float) = 0
		[Toggle] _UseRawVertexColor ("Use Raw Vertex Color", Float) = 0
		[Toggle] _Stepalphabyvertexcolor ("Step alpha by vertex color", Float) = 0
		_VertexColor ("Vertex Color", Range(0, 1)) = 0
		_MainTex ("MainTex", 2D) = "white" {}
		_MainTexMovement ("MainTex Movement", Vector) = (0,0,0,0)
		[RemapSliders] _HeightMaskSmoothness ("Height Mask Smoothness", Vector) = (0,0,0,0)
		[Toggle] _FlipHeightMask ("Flip Height Mask", Float) = 0
		[Header(BASE)] [Header(.)] _SkinColor ("Skin Color", Color) = (1,1,1,0)
		[HDR] _Tint ("Tint", Color) = (1,1,1,1)
		_HueStr ("HueStr", Range(0, 1)) = 1
		_HueShifts ("HueShifts", Vector) = (0,0,0,0)
		_VertexGhost ("VertexGhost", Float) = 0
		[Header(BASE)] [Header(.)] [HDR] _BaseColor ("BaseColor", Color) = (1,1,1,0)
		_BaseSmooth ("BaseSmooth", Range(0, 1)) = 0
		[Header(1)] [Header(.)] [HDR] _Color1 ("Color1", Color) = (1,1,1,0)
		_Smooth1 ("Smooth1", Range(0, 1)) = 0
		_Height1 ("Height1", Float) = 0
		[SingleLineTexture] _Texture1 ("Texture1", 2D) = "white" {}
		_UV1 ("UV1", Float) = 1
		_Tex1Movement ("Tex1 Movement", Vector) = (0,0,0,0)
		[Toggle] _Flip1 ("Flip 1", Float) = 0
		[Toggle] _Triplanar1On ("Triplanar 1 On", Float) = 0
		[RemapSliders] _Remap1 ("Remap1", Vector) = (0,1,0,0)
		[Toggle] _UseHeightMask1 ("Use Height Mask 1", Float) = 0
		[Header(2)] [Header(.)] [HDR] _Color2 ("Color2", Color) = (1,1,1,0)
		_Smooth2 ("Smooth2", Range(0, 1)) = 0
		_Height2 ("Height2", Float) = 0
		[SingleLineTexture] _Texture2 ("Texture2", 2D) = "white" {}
		_UV2 ("UV2", Float) = 1
		_Tex2Movement ("Tex2 Movement", Vector) = (0,0,0,0)
		[Toggle] _Flip2 ("Flip 2", Float) = 0
		[Toggle] _Triplanar2On ("Triplanar 2 On", Float) = 0
		[RemapSliders] _Remap2 ("Remap2", Vector) = (0,1,0,0)
		[Toggle] _UseHeightMask2 ("Use Height Mask 2", Float) = 0
		[Header(3)] [Header(.)] [HDR] _Color3 ("Color3", Color) = (1,1,1,0)
		_Smooth3 ("Smooth3", Range(0, 1)) = 0
		_Height3 ("Height3", Float) = 0
		[SingleLineTexture] _Texture3 ("Texture3", 2D) = "white" {}
		_UV3 ("UV3", Float) = 1
		_Tex3Movement ("Tex3 Movement", Vector) = (0,0,0,0)
		[Toggle] _Flip3 ("Flip 3", Float) = 0
		[Toggle] _Triplanar3On ("Triplanar 3 On", Float) = 0
		[RemapSliders] _Remap3 ("Remap3", Vector) = (0,1,0,0)
		[Toggle] _UseHeightMask3 ("Use Height Mask 3", Float) = 0
		[Header(3)] [Header(.)] [HDR] _Color4 ("Color4", Color) = (1,1,1,0)
		_Smooth4 ("Smooth4", Range(0, 1)) = 0
		_Height4 ("Height4", Float) = 0
		[SingleLineTexture] _Texture4 ("Texture4", 2D) = "white" {}
		_UV4 ("UV4", Float) = 1
		_Tex4Movement ("Tex4 Movement", Vector) = (0,0,0,0)
		[Toggle] _Flip4 ("Flip 4", Float) = 0
		_PointPing ("PointPing", Float) = 0
		_Opacity ("Opacity", Range(0, 1)) = 1
		_StatusGlow ("StatusGlow", Range(0, 1)) = 0
		[HDR] _StatusColor ("StatusColor", Color) = (2.600001,0.5094339,4,1)
		[Toggle] _Triplanar4On ("Triplanar 4 On", Float) = 0
		[RemapSliders] _Remap4 ("Remap4", Vector) = (0,1,0,0)
		[Toggle] _UseHeightMask4 ("Use Height Mask 4", Float) = 0
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}
		[HideInInspector] _AlphaClip ("__clip", Float) = 0
		[HideInInspector] _PeakQuest ("PeakQuest", Float) = 1
	}

	// PEAK's W/Character (players, items, most props) rewritten for the Quest with stereo support (single pass
	// instanced / multiview), from the game's compiled Vulkan programs (scripts/shader_spirv.py + scripts/clean_glsl.py,
	// the Forward pass; vertex inputs: uv1 on location 3, uv0 on 4, colour on 5):
	//   - alpha: dithered by _Opacity, by vertex colour red (_PointPing; with _VertexGhost, a ghost that fades out
	//     close to the camera), and optionally by _MainTex's alpha (stepped by vertex colour red);
	//   - albedo: _MainTex (scrolling) times the base colour and four layers masked by a texture's red (mesh UVs from
	//     uv1 or world triplanar, scrolling, optionally masked by a height ramp over uv1.y), tinted by _Tint or the
	//     player's _SkinColor, by vertex colour, hue shifted;
	//   - light: the game's light volume as ambient (clamped), a toon ramp from N.L with the shadow, GGX, the layers'
	//     heights bump the normal, a status glow (_StatusColor) at grazing angles;
	//   - _INTERACTABLE_ON: the orange highlight of what the player looks at: moving stripes plus an outline. The
	//     original outline compares the depth texture around the pixel; in multi-pass VR the depth texture during the
	//     opaque pass is another eye's or the previous frame's, so the outline here is a rim from the view angle. The
	//     original's other screen-space edge highlight from the depth texture is left out.
	SubShader
	{
		Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
		LOD 200
		Cull Off

		HLSLINCLUDE
		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
		#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

		CBUFFER_START(UnityPerMaterial)
			float4 _BaseColor;
			float4 _MainTex_ST;
			float4 _SkinColor;
			float4 _Tint;
			float4 _Color1;
			float4 _Color2;
			float4 _Color3;
			float4 _Color4;
			float4 _HueShifts;
			float4 _StatusColor;
			float2 _MainTexMovement;
			float2 _Tex1Movement;
			float2 _Tex2Movement;
			float2 _Tex3Movement;
			float2 _Tex4Movement;
			float2 _Remap1;
			float2 _Remap2;
			float2 _Remap3;
			float2 _Remap4;
			float2 _HeightMaskSmoothness;
			float _BaseSmooth;
			float _Smooth1;
			float _Smooth2;
			float _Smooth3;
			float _Smooth4;
			float _Height1;
			float _Height2;
			float _Height3;
			float _Height4;
			float _UV1;
			float _UV2;
			float _UV3;
			float _UV4;
			float _Flip1;
			float _Flip2;
			float _Flip3;
			float _Flip4;
			float _Triplanar1On;
			float _Triplanar2On;
			float _Triplanar3On;
			float _Triplanar4On;
			float _UseHeightMask1;
			float _UseHeightMask2;
			float _UseHeightMask3;
			float _UseHeightMask4;
			float _FlipHeightMask;
			float _HueStr;
			float _SpecularPower;
			float _AddSpecular;
			float _NoShadowSpec;
			float _UseSkinTone;
			float _UseRawVertexColor;
			float _UseTextureAlpha;
			float _Stepalphabyvertexcolor;
			float _VertexColor;
			float _VertexGhost;
			float _PointPing;
			float _Opacity;
			float _StatusGlow;
			float _Interactable;
		CBUFFER_END

		TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
		TEXTURE2D(_Texture1); SAMPLER(sampler_Texture1);
		TEXTURE2D(_Texture2); SAMPLER(sampler_Texture2);
		TEXTURE2D(_Texture3); SAMPLER(sampler_Texture3);
		TEXTURE2D(_Texture4); SAMPLER(sampler_Texture4);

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
			output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
			output.normalWS = TransformObjectToWorldNormal(input.normalOS);
			output.positionCS = TransformWorldToHClip(output.positionWS);
			output.uv = float4(input.uv0, input.uv1);
			output.color = input.color;
			return output;
		}

		static const float DitherBayer[64] = {
			1, 49, 13, 61, 4, 52, 16, 64, 33, 17, 45, 29, 36, 20, 48, 32, 9, 57, 5, 53, 12, 60, 8, 56, 41, 25, 37, 21, 44, 28, 40, 24,
			3, 51, 15, 63, 2, 50, 14, 62, 35, 19, 47, 31, 34, 18, 46, 30, 11, 59, 7, 55, 10, 58, 6, 54, 43, 27, 39, 23, 42, 26, 38, 22 };

		float4 MainTex(float2 uv0)
		{
			return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv0 * _MainTex_ST.xy + _MainTex_ST.zw + _TimeParameters.x * _MainTexMovement);
		}

		// Dithered opacity, vertex colour fades and the texture's alpha; clipped at 0.5
		void CharacterClip(Varyings input, float4 mainTex)
		{
			float vertexRed = input.color.r;
			float ping = saturate(vertexRed - _PointPing + 1.0);
			float2 toCamera = _WorldSpaceCameraPos.xz - input.positionWS.xz;
			float near = smoothstep(0.0, 1.0, saturate((length(toCamera) - 1.0) * 5.0));
			float ghost = saturate(_UseRawVertexColor != 0 ? near : near + 1.0 - vertexRed);
			float opacity = saturate(ping * lerp(1.0, ghost, _VertexGhost) * _Opacity * 1.00001);
			uint2 p = uint2(input.positionCS.xy) & 7;
			float alpha = opacity >= DitherBayer[p.y * 8 + p.x] / 64.0 ? 1.0 : 0.0;
			if (_UseTextureAlpha != 0)
				alpha *= _Stepalphabyvertexcolor != 0 ? (vertexRed >= mainTex.a ? 1.0 : 0.0) : mainTex.a;
			clip(alpha - 0.5);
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
			#pragma multi_compile_local_fragment _ _INTERACTABLE_ON

			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

			// A layer's mask: its texture's red (UVs from uv1 or triplanar, scaled, scrolling), flipped, optionally
			// times the height mask, remapped and smoothed, times the layer colour's alpha
			float LayerMask(TEXTURE2D_PARAM(tex, samp), float triplanar, float2 meshUV, float2 triUV, float scale,
				float2 movement, float flip, float useHeight, float heightMask, float2 remap, float alpha)
			{
				float2 uv = (triplanar != 0 ? triUV : meshUV) * scale + _TimeParameters.x * movement;
				float m = SAMPLE_TEXTURE2D(tex, samp, uv).r;
				m = flip != 0 ? 1.0 - m : m;
				m = useHeight != 0 ? m * heightMask : m;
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

				float4 mainTex = MainTex(input.uv.xy);
				CharacterClip(input, mainTex);

				float3 positionWS = input.positionWS;
				float3 normalWS = normalize(input.normalWS);
				float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);

				// Layers
				float3 world = positionWS * 0.1;
				float2 triUV = abs(normalWS.x) >= abs(normalWS.z) ? world.zy : world.xy;
				triUV = abs(normalWS.y) >= 0.7 ? world.xz : triUV;
				float2 meshUV = input.uv.zw;
				float heightMask = smoothstep(0.0, 1.0, saturate((meshUV.y - _HeightMaskSmoothness.x) / (_HeightMaskSmoothness.y - _HeightMaskSmoothness.x)));
				heightMask = _FlipHeightMask != 0 ? 1.0 - heightMask : heightMask;
				// (layer 1's height mask zeroes it in the game's program)
				float a1 = LayerMask(TEXTURE2D_ARGS(_Texture1, sampler_Texture1), _Triplanar1On, meshUV, triUV, _UV1, _Tex1Movement, _Flip1, _UseHeightMask1, 0.0, _Remap1, _Color1.a);
				float a2 = LayerMask(TEXTURE2D_ARGS(_Texture2, sampler_Texture2), _Triplanar2On, meshUV, triUV, _UV2, _Tex2Movement, _Flip2, _UseHeightMask2, heightMask, _Remap2, _Color2.a);
				float a3 = LayerMask(TEXTURE2D_ARGS(_Texture3, sampler_Texture3), _Triplanar3On, meshUV, triUV, _UV3, _Tex3Movement, _Flip3, _UseHeightMask3, heightMask, _Remap3, _Color3.a);
				float a4 = LayerMask(TEXTURE2D_ARGS(_Texture4, sampler_Texture4), _Triplanar4On, meshUV, triUV, _UV4, _Tex4Movement, _Flip4, _UseHeightMask4, heightMask, _Remap4, _Color4.a);
				float4 a = float4(a1, a2, a3, a4);

				float3 albedo = lerp(lerp(lerp(lerp(_BaseColor.rgb, _Color1.rgb, a1), _Color2.rgb, a2), _Color3.rgb, a3), _Color4.rgb, a4);
				albedo *= _UseSkinTone != 0 ? _SkinColor.rgb : _Tint.rgb;
				albedo *= mainTex.rgb * lerp(input.color.r, 1.0, _VertexColor);
				albedo *= _UseRawVertexColor != 0 ? input.color.rgb : 1.0;
				albedo = lerp(albedo, HueShift(albedo, dot(a, _HueShifts)), _HueStr);

				// The layers' heights bump the normal (surface gradient from screen-space derivatives)
				float height = dot(a, float4(_Height1, _Height2, _Height3, _Height4));
				float3 dpdx = ddx(positionWS);
				float3 dpdy = ddy(positionWS);
				float3 surfX = cross(dpdy, normalWS);
				float3 surfY = cross(normalWS, dpdx);
				float det = dot(dpdx, surfX);
				float3 gradient = sign(det) * (ddx(height) * surfX + ddy(height) * surfY);
				float3 bumpedWS = normalize(abs(det) * normalWS - gradient * 0.015);

				float smooth = lerp(lerp(lerp(lerp(_BaseSmooth, _Smooth1, a1), _Smooth2, a2), _Smooth3, a3), _Smooth4, a4);
				float rough = 1.0 - smooth;

				float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
				Light light = GetMainLight(shadowCoord);
				float3 lightDir = light.direction;
				float atten = clamp(light.shadowAttenuation * light.distanceAttenuation, 0.01, 1.0);
				float lightMax = max(max(light.color.r, light.color.g), light.color.b) + 1e-7;
				float3 lightTone = light.color / lightMax;

				// Toon ramp of the main light, blended with its shadow
				float ramp = smoothstep(0.0, 1.0, saturate(dot(bumpedWS, lightDir) * 2.0));
				float lit = min(ramp, atten);
				lit = max((smoothstep(0.0, 1.0, saturate((lit - 0.45) * 10.0)) + lit) * 0.5, 0.01);

				// GGX highlight
				float3 halfDir = normalize(lightDir + viewDirWS);
				float NdotH = saturate(dot(bumpedWS, halfDir));
				float r2 = clamp(rough * rough, 0.001, 1.0);
				float d = (r2 - 1.0) * NdotH * NdotH + 1.0;
				float D = r2 / (d * d * PI);
				float spec = pow(max(D, 1e-6), _SpecularPower);
				float diffuse = spec * _AddSpecular + min(D * 0.5 + 0.5, 1.0);

				// The light volume as ambient, its brightness held near its colour
				float3 gridPos = ((positionWS + normalWS * 2.0 - _GridOffset) / _RaySpacing + 0.5) / _GridRes;
				float3 ambient = SAMPLE_TEXTURE3D(_LightMap, sampler_LightMap, gridPos).rgb * _AmbienceStrength;
				ambient = ambient * (1.0 - _AmbienceMin) + _AmbienceMin;
				float3 ambientTone = ambient * rsqrt(max(dot(ambient, ambient), 1e-12));
				ambient = min(max(ambient, 0.0), (1.0 - ambientTone) * 0.3 + ambientTone);

				float3 color = albedo * (diffuse * lightTone * lightTone * lightMax * lit + spec * _NoShadowSpec + ambient);

			#ifdef _INTERACTABLE_ON
				// Moving diagonal stripes (world triplanar) and an outline (here: a rim from the view angle)
				float2 stripeUV = abs(normalWS.x) >= abs(normalWS.z) ? positionWS.zy : positionWS.xy;
				stripeUV = abs(normalWS.y) >= 0.7 ? positionWS.xz : stripeUV;
				stripeUV -= 0.5;
				stripeUV = float2(dot(stripeUV, float2(0.70710677, 0.70710677)), dot(stripeUV, float2(-0.70710677, 0.70710677))) + 0.5;
				float2 stripes = abs(frac(stripeUV * float2(6.0, 1.0) + float2(_TimeParameters.x, 0.0)) * 2.0 - 1.0) - float2(0.5, 1.0);
				stripes = 1.0 - stripes / max(abs(ddx(stripes)) + abs(ddy(stripes)), 1e-5);
				float stripe = saturate(min(stripes.x, stripes.y)) * 0.015 + 0.005;
				float rim = smoothstep(0.0, 1.0, saturate((0.6 - saturate(dot(normalWS, viewDirWS))) * 5.0));
				color += max(rim, stripe) * _Interactable * float3(11.17937, 2.975952, 0.0);
			#endif

				// Status glow at grazing angles
				float grazing = smoothstep(0.0, 1.0, saturate((saturate(1.25 - dot(normalWS, viewDirWS)) - 0.5) * 10.0));
				color = lerp(color, _StatusColor.rgb, grazing * _StatusGlow);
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
			#pragma vertex shadowVert
			#pragma fragment depthFrag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
			#pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

			float3 _LightDirection;
			float3 _LightPosition;

			Varyings shadowVert(Attributes input)
			{
				Varyings output = vert(input);
			#if _CASTING_PUNCTUAL_LIGHT_SHADOW
				float3 lightDirectionWS = normalize(_LightPosition - output.positionWS);
			#else
				float3 lightDirectionWS = _LightDirection;
			#endif
				output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(output.positionWS, normalize(output.normalWS), lightDirectionWS)));
				return output;
			}

			half4 depthFrag(Varyings input) : SV_Target
			{
				CharacterClip(input, MainTex(input.uv.xy));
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
			#pragma fragment depthFrag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

			half4 depthFrag(Varyings input) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
				CharacterClip(input, MainTex(input.uv.xy));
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
				CharacterClip(input, MainTex(input.uv.xy));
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
