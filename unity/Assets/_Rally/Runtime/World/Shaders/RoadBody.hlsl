// The road body (vegkropp): GPU twin of Rally.Core.RoadBody (Core/RoadBody.cs). Carve.compute includes it; every #define below
// must equal its C# constant (RoadBodyHlslParityTests reads this file and checks them).
#ifndef RALLY_ROAD_BODY_INCLUDED
#define RALLY_ROAD_BODY_INCLUDED

#define BODY_FLAG 4u               // RoadBody.Body
#define BODY_DITCH_LEFT 8u         // RoadBody.DitchLeft
#define BODY_DITCH_RIGHT 16u       // RoadBody.DitchRight
#define BODY_DEEP 32u              // RoadBody.Deep
#define BODY_ROCK 64u              // RoadBody.Rock
#define BODY_STREAM 128u           // RoadBody.Stream
#define BODY_MOUTH 8192u           // RoadBody.Mouth
#define BODY_FILL_RUN 3.0          // RoadBody.FillRun
#define BODY_FILL_KNEE 1.5         // RoadBody.FillKnee
#define BODY_FILL_RUN_LOW 1.5      // RoadBody.FillRunLow
#define BODY_DITCH_RUN 3.0         // RoadBody.DitchRun
#define BODY_BACK_RUN 2.0          // RoadBody.BackRun
#define BODY_ROCK_RUN 0.2          // RoadBody.RockRun
#define BODY_WALL_RUN 0.2          // RoadBody.WallRun
#define BODY_SHALLOW_DEPTH 0.5     // RoadBody.ShallowDepth
#define BODY_SHALLOW_BOTTOM 0.8    // RoadBody.ShallowBottom
#define BODY_DEEP_DEPTH 1.0        // RoadBody.DeepDepth
#define BODY_DEEP_BOTTOM 0.5       // RoadBody.DeepBottom

bool BodyHasDitch(uint flags, float u) { return (flags & (u >= 0.0 ? BODY_DITCH_LEFT : BODY_DITCH_RIGHT)) != 0u; }

// The fill face x m past the band's edge: 1:3 down to the knee, then 1:1.5.
float BodyLower(float top, float x)
{
    float knee = BODY_FILL_KNEE * BODY_FILL_RUN;
    return x <= knee ? top - x / BODY_FILL_RUN : top - BODY_FILL_KNEE - (x - knee) / BODY_FILL_RUN_LOW;
}

// The cut face (ditch on that side, if any) x m past the band's edge.
float BodyUpper(float top, float x, uint flags, float u)
{
    float run = (flags & BODY_ROCK) != 0u ? BODY_ROCK_RUN : BODY_BACK_RUN;
    if (!BodyHasDitch(flags, u)) return top + x / run;
    bool deep = (flags & BODY_DEEP) != 0u;
    float depth = deep ? BODY_DEEP_DEPTH : BODY_SHALLOW_DEPTH, bottom = deep ? BODY_DEEP_BOTTOM : BODY_SHALLOW_BOTTOM, inner = depth * BODY_DITCH_RUN;
    if (x <= inner) return top - x / BODY_DITCH_RUN;
    if (x <= inner + bottom) return top - depth;
    return top - depth + (x - inner - bottom) / run;
}

// Where the fill face meets ground rise m under the band.
float BodyToeX(float rise) { return rise <= BODY_FILL_KNEE ? rise * BODY_FILL_RUN : BODY_FILL_KNEE * BODY_FILL_RUN + (rise - BODY_FILL_KNEE) * BODY_FILL_RUN_LOW; }

// How far a ditch is under the ground it is cut into, s m past its upper edge.
float BodyDitchDip(float s, uint flags)
{
    bool deep = (flags & BODY_DEEP) != 0u;
    float depth = deep ? BODY_DEEP_DEPTH : BODY_SHALLOW_DEPTH, bottom = deep ? BODY_DEEP_BOTTOM : BODY_SHALLOW_BOTTOM, inner = depth * BODY_DITCH_RUN;
    float run = (flags & BODY_ROCK) != 0u ? BODY_ROCK_RUN : BODY_BACK_RUN;
    if (s <= 0.0) return 0.0;
    if (s <= inner) return s / BODY_DITCH_RUN;
    if (s <= inner + bottom) return depth;
    return max(0.0, depth - (s - inner - bottom) / run);
}

// RoadBody.Height: a fill (ground under the band) with a ditch side runs down its face to the toe and cuts the ditch into the ground
// there; otherwise the ground clamped between the fill face and the cut face (with the N200 ditch); then the 5:1 end wall at the reach.
float BodyHeight(float top, float ground, float x, uint flags, float u, float reach)
{
    if (x <= 0.0) return top;
    float h;
    float rise = top - ground;
    if (BodyHasDitch(flags, u) && rise > 0.0)
    {
        float toe = BodyToeX(rise);
        h = x <= toe ? BodyLower(top, x) : ground - BodyDitchDip(x - toe, flags);
    }
    else h = min(max(ground, BodyLower(top, x)), BodyUpper(top, x, flags, u));
    float wall = max(0.0, reach - x) / BODY_WALL_RUN;   // past the reach: the ground
    return clamp(h, ground - wall, ground + wall);
}

// RoadBody.Claims: BodyHeight(...) != ground without working the height out.
bool BodyClaims(float top, float ground, float x, uint flags, float u, float reach)
{
    if (x <= 0.0) return true;
    if (x >= reach) return false;
    float rise = top - ground;
    if (BodyHasDitch(flags, u) && rise > 0.0)
    {
        bool deep = (flags & BODY_DEEP) != 0u;
        float depth = deep ? BODY_DEEP_DEPTH : BODY_SHALLOW_DEPTH, bottom = deep ? BODY_DEEP_BOTTOM : BODY_SHALLOW_BOTTOM;
        float run = (flags & BODY_ROCK) != 0u ? BODY_ROCK_RUN : BODY_BACK_RUN;
        return x < BodyToeX(rise) + depth * BODY_DITCH_RUN + bottom + depth * run;
    }
    return ground < BodyLower(top, x) || ground > BodyUpper(top, x, flags, u);
}

#endif
