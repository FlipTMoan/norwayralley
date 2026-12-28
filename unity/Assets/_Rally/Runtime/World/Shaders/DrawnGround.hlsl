// The ground as the clipmap draws it (2026-12-25), for the clipmap itself and for what must lie on it: streams (Rally/Water) and waterfalls.
// GroundHeight (TerrainGround.hlsl) is the ground's true height; a ring with 16 m cells draws straight lines between its vertices, metres over
// or under that on a hillside. Include after TerrainGround.hlsl. CPU twins: Clipmap.Morph, Clipmap.DrawnAt.
#ifndef RALLY_DRAWN_GROUND
#define RALLY_DRAWN_GROUND

float _ClipMorphOff; // 0 the rings go over to each other; 2 only their very edges meet (no slits, but strips still jump; cheap); 1 as before 2026-12-25 (&morph=0, comparing)
float4 _ClipView;   // Clipmap.ShareView, the near ground only: the camera's xz, the finest cell (m), the number of rings (0: no clipmap)

// How far a ring's vertex has gone over to the ring outside it: 0 up to 24 cells from the camera (along x or z), 1 from 29.5. A ring reaches at least 30 cells, so its
// outermost triangles are the coarser ring's: nothing jumps when the rings move on with the car, and nothing gapes between them.
float ClipMorph(float2 wxz, float cell)
{
    if (_ClipMorphOff > 0.5 || cell * 1.5 > _ClipView.z * exp2(_ClipView.w - 1)) return 0;   // the outermost ring has none outside it
    float2 d = abs(wxz - _ClipView.xy);
    return saturate((max(d.x, d.y) / cell - 24) / 5.5);
}

// The two vertices of the ring outside (cells twice as large) whose mean is its surface at a vertex of this one: the vertex itself twice, the ends of
// the edge it halves, or of the diagonal (i + 1, j) – (i, j + 1) that splits the square it lies in.
float2 ClipParentStep(float2 wxz, float cell)
{
    float2 h = wxz / (2 * cell), odd = step(0.25, abs(h - round(h)));
    return odd.x * odd.y > 0.5 ? float2(cell, -cell) : odd * cell;
}

// The far terrain's own triangles at a point (FarTerrain: a Clipmap with 256 m cells, the same split): what the outermost ring's edge must meet, or the sky shows between them.
bool FarSurface(float2 wxz, out float h)
{
    float2 g = wxz / 256, c = floor(g), f = g - c;
    float hb, hc, hd; h = 0;
    bool under = f.x + f.y <= 1;
    if (!FarDrawn((c + float2(1, 0)) * 256, hb) || !FarDrawn((c + float2(0, 1)) * 256, hc) || !FarDrawn((c + (under ? 0 : 1)) * 256, hd)) return false;
    h = under ? hd + (hb - hd) * f.x + (hc - hd) * f.y : hd + (hc - hd) * (1 - f.x) + (hb - hd) * (1 - f.y);
    return true;
}

// The drawn ground at a point (without the rings' care for a road's band: nothing that asks here lies on one); the true ground beyond the rings.
// A ring's plain surface is straight lines between its vertices: a weighted mean of the three round the point, and where the ring goes over to the one
// outside it, of that one's three as well. One loop over them, so the ground's lookup stands in the program once: written out it stood there nine times a
// call, and the water's vertex program was the largest of all (2026-12-28).
float DrawnGround(float2 wxz, out float found)
{
    float cell = _ClipView.z, a = 0;
    int levels = (int)_ClipView.w, points = 1;   // 1: no ring here
    [loop] for (int k = 0; k < levels; k++)
    {
        float2 d = abs(wxz - floor(_ClipView.xy / (2 * cell)) * (2 * cell));
        if (max(d.x, d.y) < 32 * cell) { a = ClipMorph(wxz, cell); points = a > 0 ? 6 : 3; break; }
        cell *= 2;
    }
    float h = 0; found = 1;
    [loop] for (int i = 0; i < points; i++)
    {
        float2 at = wxz; float w = 1;
        if (points > 1)
        {
            float size = i < 3 ? cell : 2 * cell; int v = i % 3;
            float2 g = wxz / size, c = floor(g), f = g - c;
            bool under = f.x + f.y <= 1;   // the triangle on this side of the split diagonal
            at = (c + (v == 0 ? float2(1, 0) : v == 1 ? float2(0, 1) : under ? 0 : 1)) * size;
            w = v == 0 ? (under ? f.x : 1 - f.y) : v == 1 ? (under ? f.y : 1 - f.x) : abs(1 - f.x - f.y);
            w *= i < 3 ? 1 - a : a;
        }
        float there;
        h += w * GroundHeight(at, there);
        found = min(found, there);
    }
    return h;
}
#endif
