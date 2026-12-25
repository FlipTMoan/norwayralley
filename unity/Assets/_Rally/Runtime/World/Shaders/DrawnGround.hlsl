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

// One ring's plain surface at any point: straight lines between its vertices.
float ClipSurface(float2 wxz, float cell, out float found)
{
    float2 g = wxz / cell, c = floor(g), f = g - c;
    float fa, fb, fc;
    float hb = GroundHeight((c + float2(1, 0)) * cell, fa), hc = GroundHeight((c + float2(0, 1)) * cell, fb), h;
    if (f.x + f.y <= 1) { float ha = GroundHeight(c * cell, fc); h = ha + (hb - ha) * f.x + (hc - ha) * f.y; }
    else { float hd = GroundHeight((c + 1) * cell, fc); h = hd + (hc - hd) * (1 - f.x) + (hb - hd) * (1 - f.y); }
    found = min(fa, min(fb, fc));
    return h;
}

// The drawn ground at a point (without the rings' care for a road's band: nothing that asks here lies on one); the true ground beyond the rings.
float DrawnGround(float2 wxz, out float found)
{
    float cell = _ClipView.z;
    int levels = (int)_ClipView.w;
    [loop] for (int k = 0; k < levels; k++)
    {
        float2 o = floor(_ClipView.xy / (2 * cell)) * (2 * cell), d = abs(wxz - o);
        if (max(d.x, d.y) < 32 * cell)
        {
            float h = ClipSurface(wxz, cell, found), a = ClipMorph(wxz, cell);
            if (a > 0) { float f; h = lerp(h, ClipSurface(wxz, 2 * cell, f), a); found = min(found, f); }
            return h;
        }
        cell *= 2;
    }
    return GroundHeight(wxz, found);
}
#endif
