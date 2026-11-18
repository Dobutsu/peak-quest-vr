// PEAK's GD/FoliageGD, GD/FoliageGD-Opaque and W/Vine rewritten for the Quest with stereo support (single pass
// instanced / multiview), from the game's compiled Vulkan programs (scripts/shader_spirv.py + scripts/annotate_glsl.py,
// the Forward, ShadowCaster and DepthOnly passes). They share this file:
//   FOLIAGE_CUTOUT: the alpha clip and the pow highlight (GD/FoliageGD, W/Vine);
//   FOLIAGE_GD: GD/FoliageGD's own: the close dither, vertex colour AO, wind driven by the light volume;
//   FOLIAGE_VINE: W/Vine's own vertex animation and break-up instead of the leaves' wind and squish.
//   - vertex, leaves: wind (2D noise over world XZ scrolled by time; GD/FoliageGD adds the light volume's alpha as a
//     wind mask from GlobalWind, fading in from 15 m, and _Texture1 as gusts) offsets the mesh along
//     _VertexWindAmount, scaled by vertex colour red; leaves bend away from the player (PlayerPos) with
//     _UsePlayerSquish;
//   - vertex, vines: the second UV set's y is the distance along the vine (over _LengthScale, which also stretches
//     the mesh); the vine hangs (_Hang) in the middle, sways (_SwayAmount), shakes along _JitterDirection
//     (_JitterTexture, more where the light volume says it is open and GlobalWind blows), and when it breaks
//     (_BreakAmount, at _BreakPoint) its two halves fall away and it is cut at the break;
//   - fragment: _Shape (UVs swayed by the same wind) gives the leaf shape and a tint, three layers masked by a
//     texture's red (from mesh UVs offset per object, triplanar world UVs or top-down world UVs, chosen by the
//     _Triplanar1..3 floats that mirror the game's keywords) give colour, smoothness, hue shift and a height that
//     bumps the normal; light: the game's light volume as ambient, a toon ramp from N.L with the shadow, GGX, and
//     (leaves) light through the leaves seen against the sun;
//   (the original's screen-space edge highlight from the depth texture is left out: in multi-pass VR the depth texture
//   during the opaque pass is another eye's or the previous frame's; alpha to coverage is left out too, the clip is
//   always a plain clip)

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
#ifdef FOLIAGE_SHADOW_CASTER
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
float3 _LightDirection;
#endif

CBUFFER_START(UnityPerMaterial)
	float4 _HueShifts;
	float4 _Tint;
	float4 _BaseColor;
	float4 _Color1;
	float4 _Color2;
	float4 _Color3;
	float3 _VertexWindAmount;
	float2 _Remap1;
	float2 _Remap2;
	float2 _Remap3;
	float _BaseSmooth;
	float _Smooth1;
	float _Smooth2;
	float _Smooth3;
	float _Height1;
	float _Height2;
	float _Height3;
	float _UV1;
	float _UV2;
	float _UV3;
	float _Flip1;
	float _Flip2;
	float _Flip3;
	float _Triplanar1;
	float _Triplanar2;
	float _Triplanar3;
	float _UVWorldOffset;
	float _UVWindAmount;
	float _VertexOffsetMaskAmount;
	float _UsePlayerSquish;
	float _TextureInfluence;
	float _AddSpecular;
	float _HueShiftStr;
	float _FlipLightOnbackFaces;
	float _UseSimpleMask;
	float _Interactable;
#ifdef FOLIAGE_CUTOUT
	float _SpecularPower;
	float _NoShadowSpec;
	float _AlphaClip;
#endif
#ifdef FOLIAGE_GD
	float _VertexAOAmount;
	float _UseCloseDither;
	float _DisableEdgeHilghlight;
#endif
#ifdef FOLIAGE_VINE
	float4 _JitterDirection;
	float _JitterScale;
	float _JitterAmount;
	float _JitterSpeed;
	float _SwayAmount;
	float _Hang;
	float _LengthScale;
	float _BreakPoint;
	float _BreakAmount;
#endif
CBUFFER_END

TEXTURE2D(_Shape); SAMPLER(sampler_Shape);
TEXTURE2D(_Texture1); SAMPLER(sampler_Texture1);
TEXTURE2D(_Texture2); SAMPLER(sampler_Texture2);
TEXTURE2D(_Texture3); SAMPLER(sampler_Texture3);
#ifdef FOLIAGE_VINE
TEXTURE2D(_JitterTexture); SAMPLER(sampler_JitterTexture);
#endif

// The game's light volume (LightVolume / CompressableLightMap set these globally), its wind and the player
TEXTURE3D(_LightMap); SAMPLER(sampler_LightMap);
float3 _GridOffset;
float3 _GridRes;
float _RaySpacing;
float _AmbienceStrength;
float _AmbienceMin;
float GlobalWind;
float3 PlayerPos;
// Measuring (QuestPerformance.GlobalFloat _PeakQuestFoliageDebug n), bits: 1 the fragment as a flat colour (the
// cut-out only), 2 the vertex with no wind or squish (the mesh as it is), 4 the leaf's UVs not swayed by the wind (no
// light volume or noise per pixel); the forward fragment without a part, to tell what each costs: 8 the three layer
// textures, 16 the light volume, 32 the hue shift, 64 the height bump, 128 the GGX highlight and the light through
// the leaves; 0 the game's look
float _PeakQuestFoliageDebug;
#define PEAKQUEST_FOLIAGE_DEBUG(bit) ((((uint)_PeakQuestFoliageDebug) & (bit)) != 0u)

struct FoliageAttributes
{
	float4 positionOS : POSITION;
	float3 normalOS : NORMAL;
	float4 color : COLOR;
	float2 uv : TEXCOORD0;
#ifdef FOLIAGE_VINE
	float2 uv1 : TEXCOORD1;	// y: distance along the vine
#endif
	UNITY_VERTEX_INPUT_INSTANCE_ID
};

// How far along a vine the vertex is (0 at one end, 1 at the other)
float Along(FoliageAttributes input)
{
#ifdef FOLIAGE_VINE
	return input.uv1.y / _LengthScale;
#else
	return 0.0;
#endif
}

float4 LightVolume(float3 positionWS, float3 normalWS)
{
	float3 gridPos = ((positionWS + normalWS * 2.0 - _GridOffset) / _RaySpacing + 0.5) / _GridRes;
	float4 volume = SAMPLE_TEXTURE3D_LOD(_LightMap, sampler_LightMap, gridPos, 0) * _AmbienceStrength;
	return volume * (1.0 - _AmbienceMin) + _AmbienceMin;
}

#ifdef FOLIAGE_GD
// 2D simplex noise (Ashima / the Amplify noise generator), remapped to 0..1
float3 Mod289(float3 x) { return x - floor(x * (1.0 / 289.0)) * 289.0; }
float2 Mod289(float2 x) { return x - floor(x * (1.0 / 289.0)) * 289.0; }
float3 Permute(float3 x) { return Mod289((x * 34.0 + 1.0) * x); }

float WindNoise(float2 v)
{
	const float4 C = float4(0.211324865405187, 0.366025403784439, -0.577350269189626, 0.024390243902439);
	float2 i = floor(v + dot(v, C.yy));
	float2 x0 = v - i + dot(i, C.xx);
	float2 i1 = x0.x > x0.y ? float2(1.0, 0.0) : float2(0.0, 1.0);
	float4 x12 = x0.xyxy + C.xxzz;
	x12.xy -= i1;
	i = Mod289(i);
	float3 p = Permute(Permute(i.y + float3(0.0, i1.y, 1.0)) + i.x + float3(0.0, i1.x, 1.0));
	float3 m = max(0.5 - float3(dot(x0, x0), dot(x12.xy, x12.xy), dot(x12.zw, x12.zw)), 0.0);
	m = m * m;
	m = m * m;
	float3 x = 2.0 * frac(p * C.www) - 1.0;
	float3 h = abs(x) - 0.5;
	float3 a0 = x - floor(x + 0.5);
	m *= 1.79284291400159 - 0.85373472095314 * (a0 * a0 + h * h);
	float3 g;
	g.x = a0.x * x0.x + h.x * x0.y;
	g.yz = a0.yz * x12.xz + h.yz * x12.yw;
	return 130.0 * dot(m, g) * 0.5 + 0.5;
}

// The wind at a point: noise, plus gusts where the light volume says the place is open (alpha) and GlobalWind blows
float Wind(float3 positionWS, float3 normalWS)
{
	float noise = WindNoise((positionWS.xz + _TimeParameters.x) * 0.2);
	float open = smoothstep(0.0, 1.0, saturate((LightVolume(positionWS, normalWS).a - 0.2) * 5.0)) * GlobalWind;
	float fade = min(smoothstep(0.0, 1.0, saturate((distance(positionWS, _WorldSpaceCameraPos) - 15.0) * 0.04)), 1.0) * 1.05 + 0.15;
	float gust = SAMPLE_TEXTURE2D_LOD(_Texture1, sampler_Texture1, positionWS.xy * 10.0 + _TimeParameters.x, 0).r;
	return noise * 0.1 + open * fade * gust * 3.0;
}
#else
// Shader Graph's simple noise (three octaves of value noise)
float NoiseRandom(float2 uv) { return frac(sin(dot(uv, float2(12.9898, 78.233))) * 43758.5453); }

float ValueNoise(float2 uv)
{
	float2 i = floor(uv);
	float2 f = frac(uv);
	f = f * f * (3.0 - 2.0 * f);
	float bottom = lerp(NoiseRandom(i), NoiseRandom(i + float2(1.0, 0.0)), f.x);
	float top = lerp(NoiseRandom(i + float2(0.0, 1.0)), NoiseRandom(i + float2(1.0, 1.0)), f.x);
	return lerp(bottom, top, f.y);
}

float Wind(float3 positionWS, float3 normalWS)
{
	float2 uv = positionWS.xz + _TimeParameters.x;
	return ValueNoise(uv) * 0.125 + ValueNoise(uv * 0.5) * 0.25 + ValueNoise(uv * 0.25) * 0.5;
}
#endif

// The object's scale along its own axes (lengths of the object-to-world rows, as the game's program reads them)
float3 ObjectScale()
{
	float4x4 m = GetObjectToWorldMatrix();
	return float3(length(m[0].xyz), length(m[1].xyz), length(m[2].xyz));
}

// The three layers' UVs: mesh UVs offset by a random number per object, triplanar world UVs (the dominant axis picks
// the plane) or top-down world UVs, by each layer's mode (the _Triplanar float of the game's keyword enum), times
// its scale
struct LayerUVs { float2 uv1; float2 uv2; float2 uv3; };

LayerUVs LayerUVsAt(float3 positionWS, float3 normalWS, float2 uv)
{
	float3 world = positionWS * 0.1;
	float2 triUV = abs(normalWS.x) >= abs(normalWS.z) ? world.zy : world.xy;
	triUV = abs(normalWS.y) >= 0.7 ? world.xz : triUV;
	float4x4 objectToWorld = GetObjectToWorldMatrix();
	float random = frac(sin(dot(float2(objectToWorld._m03, objectToWorld._m13), float2(12.9898, 78.233))) * 43758.55);
	float2 meshUV = uv + random * _UVWorldOffset;
	float2 topUV = positionWS.xz;
	LayerUVs uvs;
	uvs.uv1 = (_Triplanar1 == 0 ? meshUV : (_Triplanar1 == 1 ? triUV : topUV)) * _UV1;
	uvs.uv2 = (_Triplanar2 == 0 ? meshUV : (_Triplanar2 == 1 ? triUV : topUV)) * _UV2;
	uvs.uv3 = (_Triplanar3 == 0 ? meshUV : (_Triplanar3 == 1 ? triUV : topUV)) * _UV3;
	return uvs;
}

// A layer's mask from its texture's red: flipped, remapped and smoothed, times the layer colour's alpha
float LayerMask(float m, float flip, float2 remap, float alpha)
{
	m = flip != 0 ? 1.0 - m : m;
	return smoothstep(0.0, 1.0, saturate((m - remap.x) / (remap.y - remap.x))) * alpha;
}

float3 LayerMasks(float r1, float r2, float r3)
{
	return float3(LayerMask(r1, _Flip1, _Remap1, _Color1.a), LayerMask(r2, _Flip2, _Remap2, _Color2.a),
		LayerMask(r3, _Flip3, _Remap3, _Color3.a));
}

float3 HueShift(float3 rgb, float shift)
{
	float3 hsv = RgbToHsv(rgb);
	hsv.x += shift;
	return HsvToRgb(float3(frac(hsv.x), hsv.y, hsv.z));
}

// Base colour and the three layers' colours, tinted and hue shifted
float3 LayerAlbedo(float3 a)
{
	float3 albedo = lerp(lerp(lerp(_BaseColor.rgb, _Color1.rgb, a.x), _Color2.rgb, a.y), _Color3.rgb, a.z) * _Tint.rgb;
	return lerp(albedo, HueShift(albedo, dot(a, _HueShifts.xyz)), _HueShiftStr);
}

float3 LayerMasksAt(float3 positionWS, float3 normalWS, float2 uv)
{
	LayerUVs uvs = LayerUVsAt(positionWS, normalWS, uv);
	return LayerMasks(SAMPLE_TEXTURE2D(_Texture1, sampler_Texture1, uvs.uv1).r,
		SAMPLE_TEXTURE2D(_Texture2, sampler_Texture2, uvs.uv2).r, SAMPLE_TEXTURE2D(_Texture3, sampler_Texture3, uvs.uv3).r);
}

float3 LayerMasksAtLod(float3 positionWS, float3 normalWS, float2 uv)
{
	LayerUVs uvs = LayerUVsAt(positionWS, normalWS, uv);
	return LayerMasks(SAMPLE_TEXTURE2D_LOD(_Texture1, sampler_Texture1, uvs.uv1, 0).r,
		SAMPLE_TEXTURE2D_LOD(_Texture2, sampler_Texture2, uvs.uv2, 0).r,
		SAMPLE_TEXTURE2D_LOD(_Texture3, sampler_Texture3, uvs.uv3, 0).r);
}

#ifdef FOLIAGE_VINE
// The vine in world space: stretched to its length, hanging, swaying, shaking, and its halves falling away when broken
float3 FoliagePositionWS(FoliageAttributes input)
{
	float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
	float3 normalWS = normalize(TransformObjectToWorldNormal(input.normalOS));
	UNITY_BRANCH
	if (PEAKQUEST_FOLIAGE_DEBUG(2u))
		return positionWS;
	float along = Along(input);
	float middle = lerp(saturate(along * 2.0), saturate(along * 2.0 - 1.0), along);
	middle = 1.0 - abs(0.5 - middle) * 2.0;

	float open = smoothstep(0.0, 1.0, saturate((LightVolume(positionWS, normalWS).a - 0.2) * 5.0)) * GlobalWind + _JitterScale;
	float jitter = (SAMPLE_TEXTURE2D_LOD(_JitterTexture, sampler_JitterTexture, (_TimeParameters.x * _JitterSpeed + along).xx, 0).r * 2.0 - 1.0) * _JitterAmount;
	float3 offset = open * jitter * _JitterDirection.xyz * (1.0 - along) * along;
	offset += mul((float3x3)GetWorldToObjectMatrix(), float3(0.0, 1.0, 0.0)) * middle * _Hang * 0.5;
	UNITY_BRANCH
	if (_BreakAmount > 0)
	{
		// (the game's program pushes the halves by the vine's colour, too)
		float3 push = LayerAlbedo(LayerMasksAtLod(positionWS, normalWS, input.uv)) * (1.0 - _BreakAmount) * 2.0;
		float3 fall = _BreakPoint >= along ? along * along * float3(0.0, -40.0, -100.0) : (1.0 - along) * (1.0 - along) * float3(0.0, 40.0, -100.0);
		offset += (fall + push) * smoothstep(0.0, 1.0, saturate(_BreakAmount * 2.0));
	}
	offset += input.positionOS.xyz * (1.0 / _LengthScale - 1.0);
	offset.x += sin(_TimeParameters.x * 0.5) * _SwayAmount * middle;
	return TransformObjectToWorld(input.positionOS.xyz + offset);
}
#else
// The mesh in world space after the wind and the player's squish
float3 FoliagePositionWS(FoliageAttributes input)
{
	float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
	UNITY_BRANCH
	if (PEAKQUEST_FOLIAGE_DEBUG(2u))
		return positionWS;
	float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
	float3 offset = (Wind(positionWS, normalWS) * 2.0 - 1.0) * _VertexWindAmount * 0.5 * (0.5 / ObjectScale());
	float squish = 1.0 - min(distance(positionWS, PlayerPos) * 0.8, 1.0);
	float3 positionOS = input.positionOS.xyz + offset * input.color.r * _VertexOffsetMaskAmount
		+ (_UsePlayerSquish != 0 ? float3(0.0, 0.0, -input.positionOS.z * squish) : 0.0);
	return TransformObjectToWorld(positionOS);
}
#endif

// The leaf UVs swayed by the wind. Per vertex, interpolated (the game's program does it per pixel, before the clip: a
// simplex noise, the light volume and the gust texture for every fragment of every leaf layer, kept or not; E4, sp40:
// 2.5-3 ms of GPU on the beach and in Tropics)
float2 ShapeUV(float2 uv, float3 positionWS, float3 normalWS, float windMask)
{
	UNITY_BRANCH
	if (PEAKQUEST_FOLIAGE_DEBUG(4u))
		return uv;
	return uv + Wind(positionWS, normalWS) * _UVWindAmount * windMask / ObjectScale().xy;
}

#ifdef FOLIAGE_GD
static const float DitherBayer[64] = {
	1, 49, 13, 61, 4, 52, 16, 64, 33, 17, 45, 29, 36, 20, 48, 32, 9, 57, 5, 53, 12, 60, 8, 56, 41, 25, 37, 21, 44, 28, 40, 24,
	3, 51, 15, 63, 2, 50, 14, 62, 35, 19, 47, 31, 34, 18, 46, 30, 11, 59, 7, 55, 10, 58, 6, 54, 43, 27, 39, 23, 42, 26, 38, 22 };

#endif

// The leaf's alpha (the shape's alpha, or its red less a fall-off from the UV centre); GD/FoliageGD dithers it away
// close to the camera, a vine is cut where it breaks (by its colour's red, as the game's program does) and past its end
float ShapeAlpha(float4 shape, float2 uv, float3 positionWS, float3 normalWS, float along, float2 pixel)
{
	float alpha = shape.a;
	if (_UseSimpleMask == 0)
	{
		alpha = shape.r + 1.0 - min(length(0.5 - uv) * 1.5, 1.0);
		alpha = max(alpha, uv.x + uv.y <= 0.01 ? 1.0 : 0.0);
	}
#ifdef FOLIAGE_GD
	if (_UseCloseDither != 0)
	{
		float near = min(smoothstep(0.0, 1.0, saturate((distance(positionWS, _WorldSpaceCameraPos) - 0.4) / 1.1)) * 1.00001, 1.0);
		uint2 p = uint2(pixel) & 7;
		alpha *= near >= DitherBayer[p.y * 8 + p.x] / 64.0 ? 1.0 : 0.0;
	}
#endif
#ifdef FOLIAGE_VINE
	float cut = 1.0;
	UNITY_BRANCH
	if (_BreakAmount > 0)
		cut = lerp(1.0, LayerAlbedo(LayerMasksAt(positionWS, normalWS, uv)).r, smoothstep(0.0, 1.0, saturate(_BreakAmount * 5.0)));
	float gap = _BreakAmount * 0.5 + 0.5;
	alpha *= saturate(cut * ((along >= gap ? 1.0 : 0.0) + (1.0 - gap >= along ? 1.0 : 0.0))) * (along <= 1.01 ? 1.0 : 0.0);
#endif
	return alpha;
}

#ifdef FOLIAGE_CUTOUT
void FoliageClip(float2 shapeUV, float2 uv, float3 positionWS, float3 normalWS, float along, float2 pixel)
{
	float4 shape = SAMPLE_TEXTURE2D(_Shape, sampler_Shape, shapeUV);
	clip(ShapeAlpha(shape, uv, positionWS, normalWS, along, pixel) - _AlphaClip);
}
#endif

// Depth-type passes (ShadowCaster, DepthOnly, DepthNormals): the moved mesh, clipped like the leaf
struct DepthVaryings
{
	float4 positionCS : SV_POSITION;
	float3 positionWS : TEXCOORD0;
	float3 normalWS : TEXCOORD1;
	float4 uvMask : TEXCOORD2;	// xy: uv, z: wind mask (vertex colour red), w: distance along a vine
	float2 shapeUV : TEXCOORD3;	// the uv swayed by the wind
	UNITY_VERTEX_OUTPUT_STEREO
};

DepthVaryings DepthVert(FoliageAttributes input)
{
	DepthVaryings output = (DepthVaryings)0;
	UNITY_SETUP_INSTANCE_ID(input);
	UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
	output.positionWS = FoliagePositionWS(input);
	output.normalWS = TransformObjectToWorldNormal(input.normalOS);
	output.uvMask = float4(input.uv, input.color.r, Along(input));
	output.shapeUV = ShapeUV(input.uv, output.positionWS, normalize(output.normalWS), input.color.r);
#ifdef FOLIAGE_SHADOW_CASTER
	output.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(output.positionWS, output.normalWS, _LightDirection)));
#else
	output.positionCS = TransformWorldToHClip(output.positionWS);
#endif
	return output;
}

half4 DepthFrag(DepthVaryings input) : SV_Target
{
	UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
#ifdef FOLIAGE_CUTOUT
	FoliageClip(input.shapeUV, input.uvMask.xy, input.positionWS, normalize(input.normalWS), input.uvMask.w, input.positionCS.xy);
#endif
#ifdef FOLIAGE_DEPTH_NORMALS
	return half4(normalize(input.normalWS), 0.0);
#else
	return input.positionCS.z;
#endif
}

#ifdef FOLIAGE_FORWARD
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

struct ForwardVaryings
{
	float4 positionCS : SV_POSITION;
	float3 positionWS : TEXCOORD0;
	float3 normalWS : TEXCOORD1;
	float4 uvMask : TEXCOORD2;	// xy: uv, z: wind mask (vertex colour red), w: distance along a vine
	float2 shapeUV : TEXCOORD3;	// the uv swayed by the wind
	float4 color : COLOR;
	UNITY_VERTEX_OUTPUT_STEREO
};

ForwardVaryings ForwardVert(FoliageAttributes input)
{
	ForwardVaryings output = (ForwardVaryings)0;
	UNITY_SETUP_INSTANCE_ID(input);
	UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
	output.positionWS = FoliagePositionWS(input);
	output.positionCS = TransformWorldToHClip(output.positionWS);
	output.normalWS = TransformObjectToWorldNormal(input.normalOS);
	output.uvMask = float4(input.uv, input.color.r, Along(input));
	output.shapeUV = ShapeUV(input.uv, output.positionWS, normalize(output.normalWS), input.color.r);
	output.color = input.color;
	return output;
}

half4 ForwardFrag(ForwardVaryings input, bool frontFace : SV_IsFrontFace) : SV_Target
{
	UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

	float3 positionWS = input.positionWS;
	float3 normalWS = normalize(input.normalWS);

	float2 uv = input.uvMask.xy;
	float4 shape = SAMPLE_TEXTURE2D(_Shape, sampler_Shape, input.shapeUV);
#ifdef FOLIAGE_CUTOUT
	clip(ShapeAlpha(shape, uv, positionWS, normalWS, input.uvMask.w, input.positionCS.xy) - _AlphaClip);
#endif
#ifdef FOLIAGE_VINE
	float3 shapeTint = shape.rgb;
#else
	float3 shapeTint = (shape.rgb - 1.0) * _TextureInfluence + 1.0;
#endif
	// Measuring (_PeakQuestFoliageDebug bit 1): the cut-out only, no layers, light or fog, to tell the shading's cost
	// from the overdraw's
	if (PEAKQUEST_FOLIAGE_DEBUG(1u))
		return half4(shapeTint * float3(0.25, 0.4, 0.15), 1.0);

	float3 a = float3(0.0, 0.0, 0.0);
	[branch] if (!PEAKQUEST_FOLIAGE_DEBUG(8u))
		a = LayerMasksAt(positionWS, normalWS, uv);

	// The layers' heights bump the normal (surface gradient from screen-space derivatives)
	float3 bumpedWS = normalWS;
	[branch] if (!PEAKQUEST_FOLIAGE_DEBUG(64u))
	{
		float height = dot(a, float3(_Height1, _Height2, _Height3));
		float3 dpdx = ddx(positionWS);
		float3 dpdy = ddy(positionWS);
		float3 surfX = cross(dpdy, normalWS);
		float3 surfY = cross(normalWS, dpdx);
		float det = dot(dpdx, surfX);
		float3 gradient = sign(det) * (ddx(height) * surfX + ddy(height) * surfY);
		bumpedWS = normalize(abs(det) * normalWS - gradient * 0.015);
	}
	bumpedWS = _FlipLightOnbackFaces != 0 && !frontFace ? -bumpedWS : bumpedWS;

	// The light volume: ambient light (rgb)
	float3 ambient = float3(0.3, 0.3, 0.3);
	[branch] if (!PEAKQUEST_FOLIAGE_DEBUG(16u))
		ambient = LightVolume(positionWS, normalWS).rgb;

	float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);
	float smooth = lerp(lerp(lerp(_BaseSmooth, _Smooth1, a.x), _Smooth2, a.y), _Smooth3, a.z);
	float rough = 1.0 - smooth;

	float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
	Light light = GetMainLight(shadowCoord);
	float3 lightDir = light.direction;
	float atten = light.shadowAttenuation * light.distanceAttenuation;
	float lightMax = max(max(light.color.r, light.color.g), light.color.b) + 1e-7;
	float3 lightTone = light.color / lightMax;

	// Toon ramp of the main light, blended with its shadow
	float ramp = smoothstep(0.0, 1.0, saturate(dot(bumpedWS, lightDir) * 2.0));
	float lit = min(ramp, clamp(atten, 0.01, 1.0));
	lit = max((smoothstep(0.0, 1.0, saturate((lit - 0.45) * 10.0)) + lit) * 0.5, 0.01);

	// GGX highlight
	float D = 0.0;
	[branch] if (!PEAKQUEST_FOLIAGE_DEBUG(128u))
	{
		float3 halfDir = normalize(lightDir + viewDirWS);
		float NdotH = saturate(dot(bumpedWS, halfDir));
		float r2 = clamp(rough * rough, 0.001, 1.0);
		float d = (r2 - 1.0) * NdotH * NdotH + 1.0;
		D = r2 / (d * d * PI);
	}
	float diffuse = min(D * 0.5 + 0.5, 1.0);
#ifdef FOLIAGE_CUTOUT
	float spec = pow(max(D, 1e-6), _SpecularPower);
	diffuse += spec * _AddSpecular;
	float3 lighting = diffuse * lightTone * lightTone * lightMax * lit + spec * _NoShadowSpec + ambient;
#else
	diffuse += D * _AddSpecular;
	float3 lighting = diffuse * lightTone * lightTone * lightMax * lit + ambient;
#endif

	float3 albedo;
	[branch] if (PEAKQUEST_FOLIAGE_DEBUG(32u))
		albedo = lerp(lerp(lerp(_BaseColor.rgb, _Color1.rgb, a.x), _Color2.rgb, a.y), _Color3.rgb, a.z) * _Tint.rgb;
	else
		albedo = LayerAlbedo(a);
#ifdef FOLIAGE_GD
	albedo *= lerp(1.0, input.color.r, _VertexAOAmount);
#endif

#ifndef FOLIAGE_VINE
	// Sunlight through the leaves, seen against the sun
	[branch] if (!PEAKQUEST_FOLIAGE_DEBUG(128u))
	{
		float3 through = lightTone * pow(saturate(dot(-lightDir, viewDirWS)), 33.0) * lightMax;
		through = through * through * through;
		albedo += albedo * through * atten;
	}
#endif

	return half4(shapeTint * lighting * albedo, 1.0);
}
#endif
