Shader "W/Vine" {
	Properties {
		// The leaves' variables of the shared CBUFFER (PeakQuestFoliage.hlsl) the vine does not use: declared, or the
		// material is not SRP Batcher compatible and the GPU Resident Drawer refuses its passes
		[HideInInspector] _VertexWindAmount ("", Vector) = (0, 0, 0, 0)
		[HideInInspector] _VertexOffsetMaskAmount ("", Float) = 0
		[HideInInspector] _UsePlayerSquish ("", Float) = 0
		[HideInInspector] _TextureInfluence ("", Float) = 1
		[HideInInspector] _FlipLightOnbackFaces ("", Float) = 0
		_SpecularPower ("Specular Power", Float) = 1
		_AddSpecular ("Add Specular", Float) = 0
		_NoShadowSpec ("No Shadow Spec", Float) = 0
		_UVWindAmount ("UV Wind Amount", Float) = 0
		_Interactable ("_Interactable", Float) = 0
		[Toggle( _INTERACTABLE_ON )] _INTERACTABLE ("INTERACTABLE", Float) = 0
		_Shape ("Shape", 2D) = "white" {}
		_UVWorldOffset ("UV World Offset", Float) = 0
		[Toggle( _USESIMPLEMASK_ON )] _UseSimpleMask ("Use Simple Mask", Float) = 0
		_AlphaClip ("AlphaClip", Range(0, 1)) = 0.5
		[HDR] _Tint ("Tint", Color) = (1,1,1,1)
		[Header(BASE)] [Header(.)] [HDR] _BaseColor ("BaseColor", Color) = (1,1,1,0)
		_BaseSmooth ("BaseSmooth", Range(0, 1)) = 0
		[Header(1)] [Header(.)] [HDR] _Color1 ("Color1", Color) = (1,1,1,0)
		_Smooth1 ("Smooth1", Range(0, 1)) = 0
		_Height1 ("Height1", Float) = 0
		[SingleLineTexture] _Texture1 ("Texture1", 2D) = "white" {}
		[KeywordEnum( UV,Triplanar,TopDown )] _Triplanar1 ("Triplanar1", Float) = 0
		_UV1 ("UV1", Float) = 1
		[RemapSliders] _Remap1 ("Remap1", Vector) = (0,1,0,0)
		[Header(2)] [Header(.)] [HDR] _Color2 ("Color2", Color) = (1,1,1,0)
		_Smooth2 ("Smooth2", Range(0, 1)) = 0
		_Height2 ("Height2", Float) = 0
		[SingleLineTexture] _Texture2 ("Texture2", 2D) = "white" {}
		[KeywordEnum( UV,Triplanar,TopDown )] _Triplanar2 ("Triplanar2", Float) = 0
		_UV2 ("UV2", Float) = 1
		[RemapSliders] _Remap2 ("Remap2", Vector) = (0,1,0,0)
		[Header(3)] [Header(.)] [HDR] _Color3 ("Color3", Color) = (1,1,1,0)
		_Smooth3 ("Smooth3", Range(0, 1)) = 0
		_Height3 ("Height3", Float) = 0
		[SingleLineTexture] _Texture3 ("Texture3", 2D) = "white" {}
		[KeywordEnum( UV,Triplanar,TopDown )] _Triplanar3 ("Triplanar3", Float) = 0
		_UV3 ("UV3", Float) = 1
		[Toggle] _Flip2 ("Flip 2", Float) = 0
		_Hang ("Hang", Float) = 0
		[Toggle] _Flip1 ("Flip 1", Float) = 0
		[Toggle] _Flip3 ("Flip 3", Float) = 0
		[RemapSliders] _Remap3 ("Remap3", Vector) = (0,1,0,0)
		_BreakPoint ("BreakPoint", Range(0, 1)) = 0.5
		_HueShiftStr ("HueShiftStr", Range(0, 1)) = 0
		_BreakAmount ("Break Amount", Range(0, 1)) = 0
		_LengthScale ("Length Scale", Float) = 0
		_HueShifts ("HueShifts", Vector) = (0,0,0,0)
		[Header(SHAKE)] [Header(.)] _JitterTexture ("Jitter Texture", 2D) = "black" {}
		_JitterScale ("Jitter Scale", Float) = 0
		_JitterAmount ("Jitter Amount", Float) = 0
		_JitterDirection ("Jitter Direction", Vector) = (0,0,0,0)
		_JitterSpeed ("Jitter Speed", Float) = 0
		_SwayAmount ("Sway Amount", Float) = 0
		[HideInInspector] _QueueOffset ("_QueueOffset", Float) = 0
		[HideInInspector] _QueueControl ("_QueueControl", Float) = -1
		[HideInInspector] [NoScaleOffset] unity_Lightmaps ("unity_Lightmaps", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_LightmapsInd ("unity_LightmapsInd", 2DArray) = "" {}
		[HideInInspector] [NoScaleOffset] unity_ShadowMasks ("unity_ShadowMasks", 2DArray) = "" {}
		[HideInInspector] _AlphaClip ("__clip", Float) = 0
		[HideInInspector] _PeakQuest ("PeakQuest", Float) = 1
	}

	// See PeakQuestFoliage.hlsl: W/Vine rewritten for the Quest with stereo support
	SubShader
	{
		Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
		LOD 200
		Cull Off

		HLSLINCLUDE
		#define FOLIAGE_CUTOUT
		#define FOLIAGE_VINE
		ENDHLSL

		Pass
		{
			Name "Forward"
			Tags { "LightMode" = "UniversalForwardOnly" }

			HLSLPROGRAM
			#pragma vertex ForwardVert
			#pragma fragment ForwardFrag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
			#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
			#pragma multi_compile_fragment _ _SHADOWS_SOFT
			#define FOLIAGE_FORWARD
			#include "PeakQuestFoliage.hlsl"
			ENDHLSL
		}

		Pass
		{
			Name "ShadowCaster"
			Tags { "LightMode" = "ShadowCaster" }
			ZWrite On ZTest LEqual ColorMask 0

			HLSLPROGRAM
			#pragma vertex DepthVert
			#pragma fragment DepthFrag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
			#pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
			#define FOLIAGE_SHADOW_CASTER
			#include "PeakQuestFoliage.hlsl"
			ENDHLSL
		}

		Pass
		{
			Name "DepthOnly"
			Tags { "LightMode" = "DepthOnly" }
			ZWrite On ColorMask R

			HLSLPROGRAM
			#pragma vertex DepthVert
			#pragma fragment DepthFrag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
			#include "PeakQuestFoliage.hlsl"
			ENDHLSL
		}

		Pass
		{
			Name "DepthNormals"
			Tags { "LightMode" = "DepthNormalsOnly" }
			ZWrite On

			HLSLPROGRAM
			#pragma vertex DepthVert
			#pragma fragment DepthFrag
			#pragma multi_compile_instancing
			#include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
			#define FOLIAGE_DEPTH_NORMALS
			#include "PeakQuestFoliage.hlsl"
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
			#include "PeakQuestFoliage.hlsl"
			#include "PeakQuestMotion.hlsl"
			ENDHLSL
		}
	}
	FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
