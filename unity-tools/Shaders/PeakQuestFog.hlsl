// The game's fog for the Quest's rewritten shaders: the light volume, the sky's gradient and GameFog(), as PEAK's
// transparent shaders compute it (GD/Water-GD, W/Peak_Transparent, W/Peak_Glass; the fog post effect does not reach
// transparent surfaces). Include after URP's Lighting.hlsl.
#ifndef PEAK_QUEST_FOG_INCLUDED
#define PEAK_QUEST_FOG_INCLUDED

// The game's light volume (LightVolume / CompressableLightMap set these globally)
TEXTURE3D(_LightMap); SAMPLER(sampler_LightMap);
float3 _GridOffset;
float3 _GridRes;
float _RaySpacing;
float _AmbienceStrength;
float _AmbienceMin;

// The game's fog (globals of its fog, sky and weather scripts)
TEXTURE2D(FogTexture); SAMPLER(samplerFogTexture);
TEXTURE2D(_WindTexture); SAMPLER(sampler_WindTexture);
float4 SkyTopColor;
float4 SkyMidColor;
float4 SkyBottomColor;
float4 DeepFogColor;
float4 WindTint;
float3 WindRotationAxis;
float3 SafeZonePosition;
float3 FogCutoutPosition;
float3 FogCenter;
float2 WindSpeed;
float WindRotationAngle;
float WindSphereScale;
float WindTextureInfluence;
float WindSkyBrightnessValue;
float WindMixInfluence;
float WindFogDensity;
float WindFogTextureDensity;
float _WeatherBlend;
float InSpace;
float HeightFogHeight;
float HeightFogAmount;
float GloomSoften;
float GloomVisibiltyOffset;
float GloomSafeZoneAmount;
float MAXFOG;
float EXTRAFOG;
float USEFOG;
float FogCutoutMin;
float FogCutoutMax;
float FogCutoutAmount;
float BandFogAmount;
float _FogSphereSize;
float FogEnabled;

float Smooth01(float x) { return smoothstep(0.0, 1.0, saturate(x)); }
float Remap(float x, float2 range) { return Smooth01((x - range.x) / (range.y - range.x)); }

float4 LightVolume(float3 p)
{
	float3 gridPos = ((p - _GridOffset) / _RaySpacing + 0.5) / _GridRes;
	return SAMPLE_TEXTURE3D(_LightMap, sampler_LightMap, gridPos) * _AmbienceStrength * (1.0 - _AmbienceMin) + _AmbienceMin;
}

// The sky's gradient seen along -dir (dir points from the surface to the eye)
float3 SkyGradient(float3 dir)
{
	float y = normalize(dir).y;
	float3 color = lerp(SkyBottomColor.rgb, SkyMidColor.rgb, saturate((-y - 0.5) / 9.5 + 1.0));
	return lerp(color, SkyTopColor.rgb, saturate(-y));
}

// The game's fog at a point: its colour and how much of it
// (farFogStart: where the far fog (MAXFOG) starts; particles start it at 50 m)
void GameFog(float3 positionWS, float3 normalWS, float3 viewDirWS, float distance, float3 lightTone,
	out float3 fogColor, out float fogAmount, float farFogStart = 0.0)
{
	// Wind fog: a texture on a sphere around the eye, rotated by the weather
	float3 axis = normalize(WindRotationAxis);
	float s, c;
	sincos(radians(WindRotationAngle), s, c);
	float oc = 1.0 - c;
	float3x3 rotation = float3x3(
		c + axis.x * axis.x * oc, axis.x * axis.y * oc - axis.z * s, axis.x * axis.z * oc + axis.y * s,
		axis.x * axis.y * oc + axis.z * s, c + axis.y * axis.y * oc, axis.y * axis.z * oc - axis.x * s,
		axis.x * axis.z * oc - axis.y * s, axis.y * axis.z * oc + axis.x * s, c + axis.z * axis.z * oc);
	float3 windDir = mul(rotation, viewDirWS);
	float2 windUV = float2(atan2(windDir.x, windDir.z) * WindSphereScale * 0.63661975, windDir.y * WindSphereScale) + _TimeParameters.x * WindSpeed;
	float wind = SAMPLE_TEXTURE2D_LOD(_WindTexture, sampler_WindTexture, windUV, 0).r;
	wind = lerp(wind, 0.5, Smooth01((abs(windDir.y) - 0.7) * 3.3333333));
	float windDensity = wind * WindFogTextureDensity + WindFogDensity;
	float skyBrightness = lerp(1.0, (SkyMidColor.r + SkyMidColor.g + SkyMidColor.b) / 3.0, WindSkyBrightnessValue);
	float3 windColor = lerp(1.0, wind, WindTextureInfluence) * skyBrightness * WindTint.rgb;
	windColor *= lerp(1.0, SkyGradient(viewDirWS), WindMixInfluence);

	// Ambient fog: the light volume near the eye, the sky further out and beyond 100 m sideways
	float4 volume = LightVolume(positionWS + normalWS * 2.0);
	float3 sky = SkyGradient(viewDirWS * float3(1.0, 0.5, 1.0));
	float3 baseColor = (volume.rgb - volume.a) * (1.0 - min(distance * 0.005, 1.0)) + sky;
	float sideways = Smooth01((abs(positionWS.x) - 100.0) / 55.0);
	baseColor = lerp(baseColor, sky, sideways);
	fogColor = lerp(baseColor, windColor, _WeatherBlend);

	// Fog noise, for the height fog's edge and the gloom
	float2 noiseUV = float2(atan2(viewDirWS.x, viewDirWS.z) / PI, viewDirWS.y * 0.5) + _TimeParameters.x * 0.01 + _WorldSpaceCameraPos.xy * 0.001;
	float noise = SAMPLE_TEXTURE2D(FogTexture, samplerFogTexture, noiseUV).r;
	noiseUV = (viewDirWS.xz / (abs(viewDirWS.y) + 1.0) + _TimeParameters.x * 0.01) * 3.0 + noise;
	noise = saturate(SAMPLE_TEXTURE2D(FogTexture, samplerFogTexture, noiseUV).r);
	float visibility = pow(noise * 2.0 + distance, 0.2) - GloomVisibiltyOffset * 0.1;
	float gloomFar = Smooth01((visibility - 0.75) * 0.8);

	// Deep fog colour, lit by the sun, none in space
	float3 deep = saturate(DeepFogColor.rgb + lightTone * 0.1 * (2.0 - noise * Smooth01((visibility - 1.5) * 2.0))) * (1.0 - InSpace);

	// Height fog and gloom
	float cameraHeight = _WorldSpaceCameraPos.y - HeightFogHeight;
	float height = positionWS.y - HeightFogHeight;
	float gloom = lerp(Smooth01(noise + height), Smooth01((height + 25.0) / 35.0), min(Smooth01((cameraHeight - 10.0) / 70.0), 1.0));
	gloom = 1.0 - lerp(gloom, Smooth01((noise + height + 10.0) * 0.05), GloomSoften);
	gloom *= gloomFar;
	float below = 1.0 - Smooth01((noise * 99.0 + height) * 0.001001) - gloom * 0.96;
	gloom = Smooth01((distance - 500.0) / 1500.0) * below + gloom * 0.96 - gloomFar;
	float heightFog = (Smooth01(cameraHeight + 0.5) * gloom + gloomFar) * HeightFogAmount;
	float safeZone = lerp(min(Smooth01(noise + length(SafeZonePosition - positionWS) - 7.0), 1.0), 1.0, Smooth01((length(SafeZonePosition - _WorldSpaceCameraPos) - 10.0) * 0.05));
	safeZone = GloomSafeZoneAmount * (safeZone * 0.8 - 0.8) + 1.0;
	fogColor = lerp(fogColor, deep, lerp(1.0, heightFog * safeZone, GloomSoften) * HeightFogAmount);

	// Distance fog: the wind's density where the eye is open to the sky, the far fog, cut out around a point
	float open = Smooth01((LightVolume(_WorldSpaceCameraPos + normalWS * 2.0).a - 0.15) * 6.6666665);
	float windFog = saturate(distance / lerp(250.0, windDensity, open));
	float far = 1.0 - Smooth01((distance - farFogStart) / MAXFOG);
	float farFog = max(1.0 - far * far + EXTRAFOG * (far * far - far * far * far * far), 0.0);
	farFog = max(sideways, farFog) * USEFOG;
	float cutout = lerp(1.0 - FogCutoutAmount, 1.0, Smooth01((length(FogCutoutPosition - positionWS) - FogCutoutMin) / (FogCutoutMax - FogCutoutMin)));
	fogAmount = lerp(farFog * cutout, windFog, _WeatherBlend);
	fogAmount += Smooth01((_WorldSpaceCameraPos.y - positionWS.y - 10.0) / 50.0) * BandFogAmount;
	fogAmount = saturate(fogAmount + heightFog * safeZone);
}

#endif
