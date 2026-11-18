// Helpers for the shaders scripts/port_shader.py ports from the game's compiled programs
#ifndef PEAK_QUEST_PORTED_INCLUDED
#define PEAK_QUEST_PORTED_INCLUDED

// Texture.Load(int3(x, y, mip)) on the camera's screen textures (texture arrays under stereo)
#define PQ_LoadX(tex, coord) LOAD_TEXTURE2D_X_LOD(tex, (coord).xy, (coord).z)

#endif
