Shader "GD/Water-GD" {
	Properties {
		_SpecularPower ("Specular Power", Float) = 1
		_Cloudtex2 ("Cloud tex", 2D) = "white" {}
		_AddSpecular ("Add Specular", Float) = 0
		_NoShadowSpec ("No Shadow Spec", Float) = 0
		_cloudscale ("cloud scale", Float) = 0.25
		_Cloudtex ("Cloud tex", 2D) = "white" {}
		_WaterTintPreFoam ("Water Tint Pre Foam", Color) = (1,1,1,0)
		_WaterTint ("Water Tint", Color) = (1,1,1,0)
		_WaterColorShallow ("Water Color Shallow", Color) = (0.3290762,0.4775463,0.8018868,0)
		_WaterColorPrimary ("Water Color Primary", Color) = (0.3290762,0.4775463,0.8018868,0)
		_WaterColorSecodary ("Water Color Secodary", Color) = (0.6775098,0.704675,0.8207547,0)
		_Depth ("Depth", Float) = 0
		_Foam ("Foam", 2D) = "white" {}
		_SeaNoise1 ("Sea Noise", 2D) = "white" {}
		_FoamTexture ("Foam Texture", Float) = 0
		_FoamDepth ("Foam Depth", Float) = 0
		[RemapSliders] _FoamSmooth ("Foam Smooth", Vector) = (0,1,0,0)
		_FoamTextureScale ("Foam Texture Scale", Float) = 1
		[HDR] _FoamTint ("Foam Tint", Color) = (1,1,1,1)
		_SeaFoamTextureScale ("Sea Foam Texture Scale", Float) = 1
		_FoamNoisespeed ("Foam Noise speed", Float) = 1
		_FoamSeanoiseamount ("Foam Sea noise amount", Float) = 0
		[Header(Sea Noise)] _SeaNoise ("Sea Noise", 2D) = "white" {}
		_SeaNoiseAmount ("Sea Noise Amount", Float) = 1
		_SeaNoiseScale ("Sea Noise Scale", Float) = 1
		_SeaNoiseSpeed ("Sea Noise Speed", Float) = 1
		[Header(Sea Foam)] _SeaFoam ("Sea Foam", 2D) = "black" {}
		_SeaFoamNoisespeed ("Sea Foam Noise speed", Float) = 1
		[RemapSliders] _SeaFoamSmoothness ("Sea Foam Smoothness", Vector) = (0,1,0,0)
		_VertexOffset ("Vertex Offset", Float) = 0
		[RemapSliders] _CloudTightness ("Cloud Tightness", Vector) = (0,1,0,0)
		_CloudIntensity ("Cloud Intensity", Float) = 0.1
		[Header(Specular)] _SpecularIntensity ("Specular Intensity", Range(0, 1)) = 1
		[RemapSliders] _Specularsmooth ("Specular smooth", Vector) = (0,0,0,0)
		[Toggle] _UseRadialMask ("Use Radial Mask", Float) = 0
		[Header(Crud)] _Crud ("Crud", 2D) = "white" {}
		_CrudColor ("Crud Color", Color) = (1,1,1,0)
		_CrudSpeed ("Crud Speed", Float) = 1
		_CrudScale ("Crud Scale", Float) = 1
		[RemapSliders] _CrudRemap ("Crud Remap", Vector) = (0,0,0,0)
		[Toggle] _FlipCrud ("Flip Crud", Float) = 1
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}
		[ToggleUI] [HideInInspector] _AddPrecomputedVelocity ("Add Precomputed Velocity", Float) = 1
		[HideInInspector] _XRMotionVectorsPass ("_XRMotionVectorsPass", Float) = 1
		[HideInInspector] _PeakQuest ("PeakQuest", Float) = 1
	}

	// PEAK's GD/Water-GD rewritten for the Quest with stereo support (single pass instanced / multiview), from the
	// game's compiled Vulkan program (scripts/shader_spirv.py + scripts/clean_glsl.py, the Forward pass; vertex inputs:
	// uv2, uv0, colour). Transparent: the depth and opaque textures it reads are the current eye's (URP copies them
	// after the opaque pass, per eye in multi-pass).
	//   - sea noise (three textures, rippling away from the player), sea foam (far and near patterns), a sun glint,
	//     foam where the water is shallow (scene depth against the water's depth, _Depth, _FoamDepth), the normal
	//     bumped by that;
	//   - colour: refraction of the scene (_CameraOpaqueTexture) blending into the water colours with depth, the sky's
	//     gradient reflected by night (_TimeOfDay), clouds reflected (_Cloudtex), crud, foam, the light volume as
	//     ambient, toon-ramped sun, GGX, a sun glint highlight;
	//   - the game's fog on top (height fog, gloom, wind fog, deep fog, distance fog: the post effect does not reach
	//     transparent surfaces), faded near the camera and the near plane, inside the fog sphere, by a radial mask
	SubShader
	{
		Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
		LOD 200
		Cull Off

		HLSLINCLUDE
		#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

		CBUFFER_START(UnityPerMaterial)
			float4 _WaterTintPreFoam;
			float4 _WaterTint;
			float4 _WaterColorShallow;
			float4 _WaterColorPrimary;
			float4 _WaterColorSecodary;
			float4 _FoamTint;
			float4 _CrudColor;
			float2 _FoamSmooth;
			float2 _SeaFoamSmoothness;
			float2 _CloudTightness;
			float2 _Specularsmooth;
			float2 _CrudRemap;
			float _SpecularPower;
			float _AddSpecular;
			float _NoShadowSpec;
			float _cloudscale;
			float _Depth;
			float _FoamTexture;
			float _FoamDepth;
			float _FoamTextureScale;
			float _SeaFoamTextureScale;
			float _FoamNoisespeed;
			float _FoamSeanoiseamount;
			float _SeaNoiseAmount;
			float _SeaNoiseScale;
			float _SeaNoiseSpeed;
			float _SeaFoamNoisespeed;
			float _VertexOffset;
			float _CloudIntensity;
			float _SpecularIntensity;
			float _UseRadialMask;
			float _CrudSpeed;
			float _CrudScale;
			float _FlipCrud;
		CBUFFER_END

		struct Attributes
		{
			float4 positionOS : POSITION;
			float3 normalOS : NORMAL;
			float4 tangentOS : TANGENT;
			float2 uv0 : TEXCOORD0;
			float4 color : COLOR;
			UNITY_VERTEX_INPUT_INSTANCE_ID
		};

		struct Varyings
		{
			float4 positionCS : SV_POSITION;
			float3 positionWS : TEXCOORD0;
			float3 normalWS : TEXCOORD1;
			float4 tangentWS : TEXCOORD2;
			float3 uvDepth : TEXCOORD3;	// xy: uv0, z: eye depth
			float4 color : COLOR;
			UNITY_VERTEX_OUTPUT_STEREO
		};

		Varyings vert(Attributes input)
		{
			Varyings output = (Varyings)0;
			UNITY_SETUP_INSTANCE_ID(input);
			UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
			float3 positionOS = input.positionOS.xyz + float3(0.0, 0.0001 * _VertexOffset, 0.0) * sin(_TimeParameters.x * 0.125);
			output.positionWS = TransformObjectToWorld(positionOS);
			output.positionCS = TransformWorldToHClip(output.positionWS);
			output.normalWS = TransformObjectToWorldNormal(input.normalOS);
			output.tangentWS = float4(TransformObjectToWorldDir(input.tangentOS.xyz), input.tangentOS.w * GetOddNegativeScale());
			output.uvDepth = float3(input.uv0, -TransformWorldToView(TransformObjectToWorld(input.positionOS.xyz)).z);
			output.color = input.color;
			return output;
		}
		ENDHLSL

		Pass
		{
			Name "Forward"
			Tags { "LightMode" = "UniversalForwardOnly" }
			Blend SrcAlpha OneMinusSrcAlpha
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
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
			#include "PeakQuestFog.hlsl"
			#pragma multi_compile_fragment _ PEAKQUEST_DEPTH_FETCH PEAKQUEST_DEPTH_FETCH_MS
			#include "PeakQuestSceneDepth.hlsl"

			TEXTURE2D(_SeaFoam); SAMPLER(sampler_SeaFoam);
			TEXTURE2D(_Foam); SAMPLER(sampler_Foam);
			TEXTURE2D(_SeaNoise); SAMPLER(sampler_SeaNoise);
			TEXTURE2D(_SeaNoise1); SAMPLER(sampler_SeaNoise1);
			TEXTURE2D(_Cloudtex); SAMPLER(sampler_Cloudtex);
			TEXTURE2D(_Cloudtex2); SAMPLER(sampler_Cloudtex2);
			TEXTURE2D(_Crud); SAMPLER(sampler_Crud);

			float3 PlayerPos;
			float _TimeOfDay;

			half4 fragScene(Varyings input, bool frontFace)
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

				float3 positionWS = input.positionWS;
				float3 normalWS = normalize(input.normalWS);
				float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);
				float distance = length(_WorldSpaceCameraPos - positionWS);
				float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);

				Light light = GetMainLight(TransformWorldToShadowCoord(positionWS));
				float3 lightDir = light.direction;
				float shadow = light.shadowAttenuation * light.distanceAttenuation;
				float lightMax = max(max(light.color.r, light.color.g), light.color.b) + 1e-7;
				float3 lightTone = light.color / lightMax;

				// Sea foam: a far and a near pattern
				float2 speed = _TimeParameters.x * float2(_SeaFoamNoisespeed, _SeaNoiseSpeed);
				float s, c;
				sincos(speed.x * 0.1, s, c);
				float2 foamUV = positionWS.xz * _SeaFoamTextureScale;
				float2 rotatedUV = float2(dot(foamUV, float2(c, s)), dot(foamUV, float2(-s, c)));
				float detail = SAMPLE_TEXTURE2D(_SeaFoam, sampler_SeaFoam, foamUV + speed.x).r;
				float foamFar = SAMPLE_TEXTURE2D(_SeaFoam, sampler_SeaFoam, foamUV / 15.0 + speed.x).r * detail;
				float foamNear = SAMPLE_TEXTURE2D(_SeaFoam, sampler_SeaFoam, rotatedUV).r * detail;
				float seaFoam = lerp(foamNear, foamFar, min(Smooth01((abs(positionWS.y - _WorldSpaceCameraPos.y) - 50.0) / 450.0), 1.0));

				// Ripples away from the player
				float toPlayer = length(PlayerPos - positionWS);
				float ripple = (1.0 - Smooth01(min(toPlayer * 0.5, 1.0))) * SAMPLE_TEXTURE2D(_Foam, sampler_Foam, (toPlayer * 0.1 - _TimeParameters.x * 0.01).xx).r;
				ripple *= Smooth01((toPlayer - 0.5) * 0.6666667);

				// Sea noise
				float2 seaUV = positionWS.xz * _SeaNoiseScale + speed.y * -0.1 + ripple;
				float seaNoise = SAMPLE_TEXTURE2D(_SeaNoise, sampler_SeaNoise, positionWS.xz * _SeaNoiseScale + speed.y + ripple).r
					* SAMPLE_TEXTURE2D(_SeaNoise1, sampler_SeaNoise1, seaUV).r * SAMPLE_TEXTURE2D(_SeaNoise, sampler_SeaNoise, seaUV * 0.1).r;
				float sea = seaNoise * _SeaNoiseAmount;

				// Sun glint on the reflected view
				float3 reflected = viewDirWS * float3(1.0, -1.0, 1.0) + sea * 0.2;
				float3 glint = lightTone * pow(saturate(dot(-lightDir, reflected)), 11.0) * lightMax;
				float3 foamSea;
				foamSea.r = Remap(glint.r * 0.4339623 + seaFoam, _SeaFoamSmoothness);
				foamSea.g = Remap(glint.g * 0.4339623 + seaFoam, _SeaFoamSmoothness);
				foamSea.b = Remap(glint.b * 0.4339623 + seaFoam, _SeaFoamSmoothness);

				// Depth of the water at this pixel (the scene behind it), 0..1 over _Depth
				float sceneDepth = LinearEyeDepth(PEAKQUEST_SCENE_DEPTH(_CameraDepthTexture, sampler_CameraDepthTexture, screenUV), _ZBufferParams);
				float depth = min(abs((sceneDepth - LinearEyeDepth(input.positionCS.z, _ZBufferParams)) / _Depth), 1.0);

				// The normal bumped by the foam and the sea noise (surface gradient), then read as a tangent-space normal
				float height = depth * foamSea.r + sea * 0.1;
				float3 dpdx = ddx(positionWS);
				float3 dpdy = ddy(positionWS);
				float3 surfX = cross(dpdy, normalWS);
				float3 surfY = cross(normalWS, dpdx);
				float det = dot(dpdx, surfX);
				float3 bumped = normalize(abs(det) * normalWS - sign(det) * (ddx(height) * surfX + ddy(height) * surfY) * 0.55);
				float invLength = rsqrt(dot(input.normalWS, input.normalWS));
				float3 tangent = input.tangentWS.xyz * invLength;
				float3 bitangent = cross(input.normalWS, input.tangentWS.xyz) * input.tangentWS.w * invLength;
				float3 n = float3(dot(float3(tangent.x, bitangent.x, normalWS.x), bumped),
					dot(float3(tangent.y, bitangent.y, normalWS.y), bumped), dot(float3(tangent.z, bitangent.z, normalWS.z), bumped));

				// Light: the light volume as ambient, toon-ramped sun, a sharp GGX highlight
				float3 ambient = LightVolume(positionWS + normalWS * 2.0).rgb;
				float NdotH = saturate(dot(n, normalize(lightDir + viewDirWS)));
				float d = NdotH * NdotH * -0.999 + 1.0;
				float D = 0.001 / (d * d * PI);
				float spec = pow(max(D, 1e-6), _SpecularPower);
				float diffuse = min(D * 0.5 + 0.5, 1.0) + spec * _AddSpecular;
				float lit = min(Smooth01(dot(n, lightDir) * 2.0), clamp(shadow, 0.01, 1.0));
				lit = max((Smooth01((lit - 0.45) * 10.0) + lit) * 0.5, 0.01);
				float3 lighting = ambient + diffuse * lightTone * lightTone * lightMax * lit + spec * _NoShadowSpec;

				// Water colour: the refracted scene in the shallows, the sea colours deeper
				float3 waterColor = lerp(_WaterColorPrimary.rgb, _WaterColorSecodary.rgb, sea);
				float2 refractUV = min(screenUV + foamSea.rg * depth * float2(0.1, 1.0), 1.0 - _CameraOpaqueTexture_TexelSize.xy * 0.5);
				float3 refracted = PEAKQUEST_SCENE_COLOR(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, refractUV) + _WaterColorShallow.rgb;
				waterColor = lerp(refracted, waterColor, Smooth01(min(depth * 10.0, 1.0)));
				float3 color = lighting * waterColor;

				// The sky reflected by night
				float4 phases = saturate((_TimeOfDay - float4(0.2113527, 0.4, 0.6705883, 0.8749981)) * float4(5.3006167, 3.6955144, 4.8918948, 8.1262016));
				float night = 1.0 - phases.x;
				night *= 1.0 - phases.y;
				night += phases.z * (1.0 - night);
				night += phases.w * (1.0 - night);
				night = (night <= 0.04045 ? night / 12.92 : pow(abs((night + 0.055) / 1.055), 2.4)) * 0.5 + 0.5;
				color = lerp(color, SkyGradient(reflected), night) * _WaterTintPreFoam.rgb;

				// Clouds reflected, dimmed by the crud
				float3 cloudDir = viewDirWS + depth * foamSea + sea;
				float4 cloudUV = cloudDir.xzxz * _cloudscale / pow(abs(cloudDir.y), 0.4) + _TimeParameters.x * float4(0.001, 0.001, -0.001, -0.001);
				float cloud = max(SAMPLE_TEXTURE2D(_Cloudtex, sampler_Cloudtex, cloudUV.zw).r, SAMPLE_TEXTURE2D(_Cloudtex2, sampler_Cloudtex2, cloudUV.xy * 2.0).r);
				cloud = Remap(cloud, _CloudTightness) * _CloudIntensity;
				float crudTex = SAMPLE_TEXTURE2D(_Crud, sampler_Crud, positionWS.xz * _CrudScale + _TimeParameters.x * _CrudSpeed + ripple).r;
				crudTex = _FlipCrud != 0 ? 1.0 - crudTex : crudTex;
				float3 crud = saturate(Remap(crudTex, _CrudRemap) + _CrudColor.rgb);
				color = saturate(color + cloud * SkyMidColor.rgb * (crud.r + crud.g + crud.b) / 3.0);

				// Foam in the shallows
				float2 foamTexUV = positionWS.xz * _FoamTextureScale + ripple;
				float foamSpeed = _TimeParameters.x * _FoamNoisespeed;
				float foamTex = 2.0 * SAMPLE_TEXTURE2D(_Foam, sampler_Foam, foamTexUV - foamSpeed * 0.5).r * SAMPLE_TEXTURE2D(_Foam, sampler_Foam, foamTexUV + foamSpeed).r - 1.0;
				float shallow = 1.0 - (_TimeParameters.y * 0.2 + 0.8) * depth * _FoamDepth * lerp(1.0, sea, _FoamSeanoiseamount);
				float foam = Remap(foamTex * _FoamTexture + shallow, _FoamSmooth);
				color += lightTone * (depth * foamSea + foam) * _FoamTint.rgb;
				color *= crud * _WaterTint.rgb;
				float edge = Smooth01(min(saturate(shadow + depth) / (foam * 0.5 + 0.5), 1.0));
				color *= saturate(edge + _WaterColorPrimary.rgb + 0.25);

				float3 fogColor;
				float fogAmount;
				GameFog(positionWS, normalWS, viewDirWS, distance, lightTone, fogColor, fogAmount);
				color = lerp(color, fogColor, fogAmount);

				// The sun glint's highlight
				float highlight = Remap(max(max(glint.r, glint.g), glint.b) * seaFoam * 3.0, _Specularsmooth);
				color += lightTone * highlight * lightMax * _SpecularIntensity * (shadow * 0.9 + 0.1);

				// Fades: near the camera, inside the fog sphere, the radial mask, vertex colour, the near plane
				float alpha = Smooth01((distance - 5.0) / 8.0);
				float sphere = Smooth01((_FogSphereSize - length(positionWS - FogCenter) + 5.0) * 0.1) - 1.0;
				float cameraInside = _FogSphereSize - length(_WorldSpaceCameraPos - FogCenter);
				sphere = (Smooth01((cameraInside - 70.0) * -0.025) * sphere + 1.0) * Smooth01((cameraInside + 12.0) / 12.0) - 1.0;
				alpha = FogEnabled * sphere * alpha + 1.0;
				alpha *= _UseRadialMask != 0 ? Smooth01((length(input.uvDepth.xy - 0.5) - 0.3) * -10.0) : 1.0;
				alpha *= input.color.r;
				alpha *= saturate((input.uvDepth.z - _ProjectionParams.y) * 3.3333333);
				return half4(color, alpha);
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
				return half4(normalize(input.normalWS), 0.0);
			}
			ENDHLSL
		}
	}
	FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
