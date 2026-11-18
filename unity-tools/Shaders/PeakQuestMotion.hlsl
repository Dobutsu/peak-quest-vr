// The XRMotionVectors pass of the rewritten shaders: Application SpaceWarp's motion vectors and depth (URP's
// XRDepthMotionPass draws every opaque that has the pass into the runtime's low-resolution motion and depth
// textures; a pixel no such pass covers gets the camera's motion at the far plane, i.e. no parallax). URP's
// ObjectMotionVectors.hlsl with APPLICATION_SPACE_WARP_MOTION, under names of our own (the shaders' shared blocks
// declare their own structs) and without its _BaseMap alpha test: a cut-out's card is solid here, and a vertex the
// shader itself moves (wind) stands where the mesh has it. scripts/add_motion_pass.py puts the pass into the shaders.
#ifndef PEAK_QUEST_MOTION_INCLUDED
#define PEAK_QUEST_MOTION_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UnityInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"

struct PeakQuestMotionAttributes
{
	float4 position : POSITION;
	float3 positionOld : TEXCOORD4;
	UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct PeakQuestMotionVaryings
{
	float4 positionCS : SV_POSITION;
	float4 positionCSNoJitter : POSITION_CS_NO_JITTER;
	float4 previousPositionCSNoJitter : PREV_POSITION_CS_NO_JITTER;
	UNITY_VERTEX_INPUT_INSTANCE_ID
	UNITY_VERTEX_OUTPUT_STEREO
};

// Beyond this view depth (metres; 0: no limit) a vertex is thrown away (QuestSpaceWarp.Far): the pass draws every
// opaque a second time, and far things move too little between two frames for their own depth to matter (the
// camera's motion at the far plane fills their pixels)
float _PeakQuestMotionFar;

PeakQuestMotionVaryings PeakQuestMotionVert(PeakQuestMotionAttributes input)
{
	PeakQuestMotionVaryings output = (PeakQuestMotionVaryings)0;
	UNITY_SETUP_INSTANCE_ID(input);
	UNITY_TRANSFER_INSTANCE_ID(input, output);
	UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

	output.positionCSNoJitter = mul(_NonJitteredViewProjMatrix, mul(UNITY_MATRIX_M, input.position));
	output.positionCS = output.positionCSNoJitter;
	// w is the view depth; a NaN position discards every triangle the vertex belongs to
	if (_PeakQuestMotionFar > 0.0 && output.positionCS.w > _PeakQuestMotionFar)
		output.positionCS = float4(0.0, 0.0, 0.0, 0.0) / 0.0;
	// Skinned meshes bring last frame's vertex (unity_MotionVectorsParams.x), the others last frame's matrix only
	float4 previous = (unity_MotionVectorsParams.x == 1) ? float4(input.positionOld, 1) : input.position;
	output.previousPositionCSNoJitter = mul(_PrevViewProjMatrix, mul(UNITY_PREV_MATRIX_M, previous));
	return output;
}

float4 PeakQuestMotionFrag(PeakQuestMotionVaryings input) : SV_Target
{
	UNITY_SETUP_INSTANCE_ID(input);
	UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
	return float4(CalcAswNdcMotionVectorFromCsPositions(input.positionCSNoJitter, input.previousPositionCSNoJitter), 1);
}

#endif
