// Trees for URP (meshes from Editor/TreeBuilder): bark and alpha-clipped foliage cards in one mesh and one draw,
// told apart by the vertex colour (r ambient occlusion, g branch flex for the wind, b 1 = foliage / 0 = bark,
// a lower → upper bark blend: grey pine plates → orange flakes, black birch base → white bark). Foliage is
// two-sided with a wrapped diffuse and a back-light term (light through the leaves), its normals point out of
// the crown (TreeBuilder bakes them) so a crown shades like a volume, not like cards. Wind sways the whole tree
// by height and flutters the branch tips by the flex weight; per-instance hue / brightness variation; snow on
// the upper faces above the snow line.
// Two instancing paths behind one keyword:
//   _RALLY_INDIRECT  RenderMeshIndirect: the instance comes from _TreeVisible[_InstanceOffset + SV_InstanceID]
//                    (Scatter.compute's visible list: world position, scale, yaw, tint, snow)
//   (off)            RenderMeshInstanced with plain object-to-world matrices (WebGL 2 fallback); tint is a
//                    hash of the position and snow comes from the _TreeSnowLine global (VegetationRenderer)
// Two SubShaders: the first (target 4.5, StructuredBuffer) for compute-class GPUs, the second (target 3.5,
// instancing only) is what GLES 3.0 / WebGL 2 picks. Both share the code below; SHADER_TARGET guards the buffer.
// _Billboard = 1: the far LOD, a quad (x −0.5..0.5, y 0..1) turned toward the camera around the y axis, showing
// the impostor frame (TreeBuilder renders LOD 0 from _ImpostorFrames.z directions into a cols × rows atlas) that
// matches the view direction, lit with the baked frame-space normals so it shades like the 3D LODs.
// Phase 1 of tasks/trees_verge_realism_20261210.md: the impostor blends the two nearest of its 16 frames (dithered pick
// per pixel); a tree in the band before a LOD switch is drawn by both buckets, each keeping its dithered share of the
// pixels (_LodFade, TreeLod in TreeCullJob.cs; the far LOD fades out before the draw distance), in every pass; foliage
// alpha grows a little with the mip level (Foliage.hlsl); colour: a stand shade fixed in UTM (512 / 256 m noise), the
// crown's core darker and bluer, the birch's autumn yellow / spring green and leaf fall (LeafSeason.hlsl).
// Winter (2026-12-11, Core/TreeWinter): deciduous trees bare by the leaf calendar or wherever snow lies, the cards showing
// procedural twigs (TwigCover) and the impostor a twig haze; snow load on the crowns from the global _TreeSnow.
// Variety (2026-12-12, World/TreeVariety): each tree's own height, width, one-sided crown, lean and droop, the pine's bare stem and
// flat top (TreeShape, from a UTM hash, every pass); airy birch crowns; broadleaf (aspen / rowan) autumn red per tree.
Shader "Rally/Tree"
{
    Properties
    {
        _BaseMap ("Foliage albedo (A = cutout)", 2D) = "white" {}
        _LeafNormal ("Foliage normal", 2D) = "bump" {}
        _BarkMap ("Bark albedo: left half lower trunk, right half upper", 2D) = "white" {}
        _BarkNormal ("Bark normal (same layout)", 2D) = "bump" {}
        _ImpostorMap ("Far trees' albedo atlas: four species a row, 4 x 4 views each (A = cutout)", 2D) = "white" {}
        _ImpostorNormal ("Far trees' frame-space normals, same layout", 2D) = "bump" {}
        _ImpostorFrames ("Impostor columns, rows, frames, rows of species in the atlas", Vector) = (4, 4, 16, 4)
        _Color ("Foliage tint", Color) = (1, 1, 1, 1)
        _BarkColor ("Bark tint", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.4
        _TintVariation ("Per-instance tint variation", Range(0, 0.5)) = 0.15
        _Translucency ("Back light through the foliage", Range(0, 2)) = 0.6
        _TranslucencyColor ("Back light colour", Color) = (0.55, 0.65, 0.2, 1)
        _TreeHeight ("Mesh height at scale 1 (m)", Float) = 15
        _Wind ("Wind sway (m at the top)", Float) = 0.35
        _WindSpeed ("Wind speed", Float) = 1.2
        _Flutter ("Branch flutter (m)", Float) = 0.08
        _SnowColor ("Snow", Color) = (0.92, 0.94, 0.97, 1)
        _Billboard ("Billboard 0/1", Float) = 0
        _Deciduous ("Bare in winter 0/1 (VegetationRenderer: birch, mountain birch, shrub)", Float) = 0
        _AutumnColor ("Autumn leaf colour (VegetationRenderer)", Color) = (0.78, 0.6, 0.16, 1)
        _LeafGain ("Leaf colour gain, linear (VegetationRenderer)", Vector) = (1, 1, 1, 0)
        _LeafCells ("Leaf atlas columns, rows (VegetationRenderer)", Vector) = (1, 2, 0, 0)
        _Early ("Autumn earlier than the birch's, months (VegetationRenderer)", Float) = 0
        _Berries ("Red berries from August 0/1 (rowan)", Float) = 0
        _BySpecies ("Leaf colour, season and crown width by the tree's own species, on the meshes of a nearer one, 0/1 (phones)", Float) = 0
        _FarKind ("Species of a far tree drawn by a MeshRenderer (-1: the instance's own)", Float) = -1
        _TreeShape ("Shape: height var, width var, one-sided, droop m (TreeVariety)", Vector) = (0, 0, 0, 0)
        _TreeShape2 ("Shape: lean, crown base, stem stretch, crown flatten (TreeVariety)", Vector) = (0, 0, 0, 0)
        _TreeShape3 ("Shape: airy leaf share, autumn red share, small-tree spread, far width (TreeVariety)", Vector) = (0, 0, 0, 0)
    }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "TerrainGround.hlsl"   // RallyEdgeShift: follows the ground's blend into the far terrain at the edge of the streamed world
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "AdditionalLights.hlsl"
    #include "SnowSeason.hlsl"
    #include "LeafSeason.hlsl"
    #include "Foliage.hlsl"

    #if defined(_RALLY_INDIRECT) && SHADER_TARGET >= 45
    #define RALLY_TREE_BUFFER 1
    struct TreeInstance { float3 pos; float scale; float yaw; uint species; float tint; float snow; };
    StructuredBuffer<TreeInstance> _TreeVisible;
    #endif
    // TreeLod.Keep (Scatter.compute twin): x, y where the dense wood near the car thins out to the tile's trees.
    float4 _TreeKeep;
    float KeepFar(float d) { return 0.5 * lerp(1.05, 0.15, saturate((d - 120) / 580)); }
    float KeepShare(float d) { return d < _TreeKeep.y ? lerp(1.025, KeepFar(_TreeKeep.y), saturate((d - _TreeKeep.x) / (_TreeKeep.y - _TreeKeep.x))) : KeepFar(d); }
    int _InstanceOffset;
    float _TreeSnowLine;
    float4 _LodFade;   // per bucket (VegetationRenderer.SetLodFade): x the LOD switch into this bucket (−1 none), y the one out of it
    // Ambient from VegetationRenderer (RenderSettings.ambientProbe seen from above and below), not SampleSH: with
    // instancing URP reads per-instance SH arrays indexed by an instance id the fragment stage of these draws never
    // has (indirect and RenderMeshInstanced alike), and the trees came out invisible while their shadows were there.
    float4 _TreeAmbientUp, _TreeAmbientDown;
    TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
    TEXTURE2D(_LeafNormal); SAMPLER(sampler_LeafNormal);
    TEXTURE2D(_BarkMap); SAMPLER(sampler_BarkMap);
    TEXTURE2D(_BarkNormal); SAMPLER(sampler_BarkNormal);
    TEXTURE2D(_ImpostorMap); SAMPLER(sampler_ImpostorMap);
    TEXTURE2D(_ImpostorNormal); SAMPLER(sampler_ImpostorNormal);
    CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST, _Color, _BarkColor, _SnowColor, _TranslucencyColor, _ImpostorFrames, _AutumnColor, _BaseMap_TexelSize, _ImpostorMap_TexelSize;
    float4 _TreeShape, _TreeShape2, _TreeShape3, _LeafGain, _LeafCells;
    float _Cutoff, _TintVariation, _Translucency, _TreeHeight, _Wind, _WindSpeed, _Flutter, _Billboard, _Deciduous, _Early, _Berries, _FarKind, _BySpecies;
    CBUFFER_END
    // The far trees are one draw of all species (World/TreeBuckets): what the materials say of the meshes' species, by species (VegetationRenderer.SetFarKinds).
    CBUFFER_START(RallyFarKinds)
    float4 _FarShape[16], _FarShape2[16], _FarShape3[16], _FarGain[16], _FarAutumn[16], _FarSize[16], _FarLod[16];   // gain: w deciduous; autumn: w months earlier; size: the picture's width and height, the tree's, berries; lod: the switch into the picture, the draw distance, whose picture, the crown's width over it
    CBUFFER_END
    struct TreeKind { float4 shape, shape2, shape3, gain, autumn; float height, berries, wide; };
    TreeKind KindOf(float species)
    {
        TreeKind k;
        uint s = (uint)clamp(species + 0.5, 0, 15.5);
        k.wide = 1;
        if (_Billboard > 0.5)
        {
            k.shape = _FarShape[s]; k.shape2 = _FarShape2[s]; k.shape3 = _FarShape3[s]; k.gain = _FarGain[s]; k.autumn = _FarAutumn[s]; k.height = _FarSize[s].z; k.berries = _FarSize[s].w;
        }
        else
        {
            k.shape = _TreeShape; k.shape2 = _TreeShape2; k.shape3 = _TreeShape3; k.gain = float4(_LeafGain.rgb, _Deciduous); k.autumn = float4(_AutumnColor.rgb, _Early); k.height = _TreeHeight; k.berries = _Berries;
        }
        if (_BySpecies > 0.5) { k.shape2 = _FarShape2[s]; k.shape3 = _FarShape3[s]; k.gain = _FarGain[s]; k.autumn = _FarAutumn[s]; k.wide = _FarLod[s].w; }
        return k;
    }

    struct Attributes
    {
        float3 positionOS : POSITION;
        float3 normalOS : NORMAL;
        float4 tangentOS : TANGENT;
        float4 color : COLOR;
        float2 uv : TEXCOORD0;
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float3 normalWS : TEXCOORD1;
        float2 uv : TEXCOORD2;
        float4 tintSnow : TEXCOORD3;   // per-instance tint, snow, stand hue and stand value (Foliage.hlsl RallyStandNoise)
        float4 color : TEXCOORD4;
        float4 tangentWS : TEXCOORD5;
        float4 fade : TEXCOORD6;       // xy the dither range this bucket keeps (TreeLod.KeepRange), z the impostor's second-frame weight, w the tree's species
        float2 uvB : TEXCOORD7;        // the impostor's second frame
    };

    float Hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
    float3 RotY(float3 v, float s, float c) { return float3(v.x * c + v.z * s, v.y, -v.x * s + v.z * c); }

    float _NatureLess;   // Core/NatureLook: under 2 the crowns' light of 2026-12-26

    // A leaf card seen edge-on is a line of leaves no crown has: it loses its leaves as it turns away (colour and depth alike, not the shadow).
    float EdgeOn(Varyings i)
    {
        float3 card = cross(ddy(i.positionWS), ddx(i.positionWS)), V = _WorldSpaceCameraPos - i.positionWS;
        float facing = abs(dot(card, V)) / max(length(card) * length(V), 1e-9);
        return _NatureLess > 1.5 || _Billboard > 0.5 || i.color.b < 0.5 ? 1 : lerp(0.25, 1, smoothstep(0.06, 0.34, facing));
    }

    // The impostor's frame for this pixel: the nearer of its two frames, or the other one for a dithered share of the
    // pixels by the second frame's weight (a different dither from the LOD fade's). Card and bark uv otherwise.
    float2 PickUV(Varyings i)
    {
        return _Billboard > 0.5 && RallyDither(i.positionCS.yx + 5.5) < i.fade.z ? i.uvB : i.uv;
    }

    // The share of a texel that is leaf: the cards' foliage, the impostor's green texels (not its bark). The impostor test is
    // the green's chroma relative to its brightness, so the dark, crown-shaded leaves count too (an absolute g - max(r, b)
    // left them green on bare winter birches) and the white, grey or warm bark does not.
    float LeafPart(Varyings i, float3 impostorRgb)
    {
        return _Billboard > 0.5 ? saturate(((impostorRgb.g - impostorRgb.b) / max(impostorRgb.g, 0.02) - 0.25) * 8) : (i.color.b > 0.5 ? 1 : 0);
    }

    // An anti-aliased line: the share of a pixel (fp texels wide) covered by a line of half-width w at distance d.
    float LineCover(float d, float w, float fp)
    {
        float we = max(w, 0.5 * fp);
        return saturate((we - d) / max(fp, 1e-3) + 0.5) * (w / we);
    }

    // Bare twigs on a deciduous foliage card, drawn in the card's own texture space (TreeBuilder cards: u from the twig's base
    // to its tip, an atlas cell of 512 x 256 texels across; FoliageAtlas.Birch lays its sprays out the same way): a main twig
    // along the middle, thinning to the tip, and side twigs at 40 degrees every 20 texels (30 until 2026-12-23) on alternate sides, shorter toward
    // the tip, a few missing. Returns the share of the pixel they cover (fp = texels per pixel): sharp lines close up, the
    // twigs' density far away (the caller dithers it into a fine haze, the purple-brown of a bare birch crown).
    float TwigCover(float2 uv, float fp)
    {
        float cell = floor(uv.y * _LeafCells.y);
        float2 p = float2(frac(uv.x * _LeafCells.x) * 512, (uv.y * _LeafCells.y - cell - 0.5) * 256);
        float ay = abs(p.y), side = p.y < 0 ? 0 : 1;
        float along01 = p.x / 512, twig = p.x > 3 && p.x < 508 ? LineCover(ay, lerp(2.4, 1.0, along01), fp) : 0;
        const float cotA = 1.19, sinA = 0.643;
        float x0 = p.x - ay * cotA;                    // where a twig through this texel leaves the main twig
        float k = round((x0 - 20 - 20 * side) / 40);
        float xb = 20 + 20 * side + 40 * k;
        float h = Hash21(float2(k, side + cell * 2) + 0.37);
        float len = (60 + 55 * h) * (1 - 0.35 * xb / 512), along = ay / sinA;
        if (xb > 15 && xb < 470 && h > 0.12 && along < len)
            twig = max(twig, LineCover(abs(x0 - xb) * sinA, lerp(1.5, 0.7, along / len), fp));
        // Far away many twigs share a pixel: their mean density inside the spray's outline. 15 % a card (8 % until 2026-12-23: a bare birch wood
        // was a stand of poles); half a dozen cards lie behind each other, so the crown is a haze one sees the hill through.
        return max(twig, 0.15 * saturate((fp - 6) / 18) * (ay < 85 * (1 - 0.3 * along01) ? 1 : 0));
    }

    float CloudNoise(float2 p)
    {
        float2 c = floor(p), f = p - c; f = f * f * (3 - 2 * f);
        return lerp(lerp(Hash21(c), Hash21(c + float2(1, 0)), f.x), lerp(Hash21(c + float2(0, 1)), Hash21(c + 1), f.x), f.y);
    }

    // Rowan berries, the atlas's red texels: 0..1.
    float Berry(float3 rgb, TreeKind kind) { return kind.berries > 0.5 ? saturate((rgb.r / max(rgb.g, 0.01) - 1.8) * 2) : 0; }
    // They hang until the end of November, also when the leaves are gone, and are green until August. (The calendar's autumn half begins on 19 July: before it _LeafSeason.z is 0.)
    bool BerriesHang() { return _LeafSeason.z > 0.5 && _LeafSeason.x < 2.3; }
    float BerriesRed(float h) { return _LeafSeason.w > 0.5 ? _LeafSeason.z * smoothstep(-2.2, -1.6, RallyLeafS(h)) : 1; }

    // Season (LeafSeason.hlsl RallyLeafOff, Core/TreeWinter): a deciduous tree loses its leaves through leaf fall (a fixed
    // per-texel pattern, so they go one by one) and is bare in winter, the calendar's or wherever snow lies, whichever comes
    // first; where a leaf is gone the card shows its twigs (TwigCover) and the impostor a fine dithered haze of them (32 %: airy, not a filled ball). Called
    // by the colour and the shadow / depth passes alike, so every pass cuts the same texels. Clips what is neither leaf, bark
    // nor twig; returns 1 for a twig pixel, 0 otherwise. fp: texels per pixel of the card's texture.
    float SeasonCut(Varyings i, TreeKind kind, float2 uv, float alpha, float3 rgb, float fp)
    {
        float twig = 0;
        UNITY_BRANCH if (kind.gain.w > 0.5)
        {
            float bare = RallyLeafOff(i.positionWS.y, (i.tintSnow.x - 0.5) * 0.3 + kind.autumn.w);   // a few days earlier or later per tree
            // Airy crowns (TreeVariety Airy, 2026-12-12): a per-tree share of the leaf clusters is missing all year, so a birch shows sky.
            float airy = kind.shape3.x * (0.3 + 0.7 * frac(i.tintSnow.x * 5.31));
            // The far picture has few texels: holes with round soft edges (clusters of five texels), not squares.
            float2 texel = uv * _ImpostorMap_TexelSize.zw;
            bool missing = _Billboard > 0.5 ? airy > 0.005 && CloudNoise(texel / 5) < 0.155 + 0.85 * airy : Hash21(floor(uv * 14 * _LeafCells.x) + 0.71) < airy;
            bool fallen = Hash21(_Billboard > 0.5 ? floor(texel / 3) : floor(uv * 96 * _LeafCells.x)) < bare;
            bool gone = LeafPart(i, rgb) > 0.5 && (missing || fallen) && !(BerriesHang() && Berry(rgb, kind) > 0.5);
            if (alpha < _Cutoff || gone)
            {
                float cover = bare <= 0 ? 0 : _Billboard > 0.5 ? (gone && alpha >= _Cutoff ? 0.32 : 0) : i.color.b > 0.5 ? TwigCover(i.uv, fp) * saturate(bare * 2) : 0;
                twig = cover > RallyDither(i.positionCS.yx + 11.3) ? 1 : 0;   // not the LOD fade's dither
                clip(twig - 0.5);
            }
        }
        else clip(alpha - _Cutoff);
        return twig;
    }

    // Every tree its own shape (World/TreeVariety, 2026-12-12), from a hash of where it stands in UTM (the same on both paths, in
    // every pass, through a rebase), within the species' ranges (_TreeShape*): for pines (a crown base set) the old tree's stretched
    // bare stem under a compressed, flat crown or a young one's lower crown (TreeVariety.Remap); height ×; crown width × (the foot
    // keeps its girth); on the 3D LODs a one-sided crown reaching toward its open side and branch droop on the flexible tips
    // (flex = vertex green). Returns the object-space point (unscaled) and the lean toward the open side (added after the yaw).
    float3 TreeShape(TreeKind kind, float3 p, float flex, float3 pos, float scale, bool billboard, out float3 lean)
    {
        float2 q = pos.xz + _VergeOrigin.xy;
        q -= floor(q / 8192) * 8192;
        float h1 = RallyHash12(q * 1.37 + 0.5), h2 = RallyHash12(q * 0.73 + 17.1), h3 = RallyHash12(q * 2.11 + 41.3), h4 = RallyHash12(q * 1.91 + 7.7);
        float h5 = frac(h1 * 7.13 + h3 * 3.1);
        float H = max(kind.height, 0.5);
        if (kind.shape2.y > 0)
        {
            float age = lerp(kind.shape2.z < 0 ? 0.5 : -0.4, 1, h4), cb = kind.shape2.y * H;
            p.y = p.y < cb ? p.y * (1 + kind.shape2.z * age) : cb * (1 + kind.shape2.z * age) + (p.y - cb) * (1 - kind.shape2.w * age);
        }
        p.y *= 1 + kind.shape.x * (2 * h1 - 1);
        // Wider: this tree's own share, a small tree for its height (ForestCover.Width), a far one (a wood thinned to its budget still closes).
        float wide = kind.wide * (1 + kind.shape.y * (2 * h2 - 1)) * clamp(pow(max(scale, 0.05), -kind.shape3.z), 1, 2)
                   * (1 + kind.shape3.w * smoothstep(150, 700, distance(pos, _WorldSpaceCameraPos)));
        p.xz *= lerp(1, wide, billboard ? 1 : saturate(p.y / (0.25 * H)));   // the impostor's quad: all of it
        float a = h3 * 6.2831853;
        float2 dir = float2(cos(a), sin(a));
        if (!billboard)
        {
            p.xz += dir * max(dot(p.xz, dir), 0) * kind.shape.z * h5;
            p.y -= kind.shape.w * frac(h2 * 5.7 + h4) * flex * dot(p.xz, p.xz) / 16;
        }
        float up = saturate(p.y / H);
        lean = float3(dir.x, 0, dir.y) * (kind.shape2.x * lerp(0.3, 1, h5) * up * up * H);
        lean += float3(-dir.y, 0, dir.x) * (max(kind.shape2.x - 0.15, 0) * 0.55 * lerp(0.3, 1, h5) * sin(up * 4.7) * H);   // a crooked stem: only what leans more than any tree of its own mesh (TreeKinds.Bent)
        return p;
    }

    // Object → world for either path. Sway: the trunk bends with (height / tree height)², branch tips flutter by the flex weight.
    void TreeToWorld(Attributes v, uint instanceID, out float3 positionWS, out float3 normalWS, out float4 tangentWS, out float2 uv, out float4 tintSnow,
                     out float4 fade, out float2 uvB, out float species)
    {
        float3 pos; float scale; float yaw;
        #if defined(RALLY_TREE_BUFFER)
        TreeInstance t = _TreeVisible[_InstanceOffset + instanceID];
        pos = t.pos; scale = t.scale; yaw = t.yaw; tintSnow = float4(t.tint, t.snow, 0, 0); species = t.species;
        #else
        UNITY_SETUP_INSTANCE_ID(v);
        float4x4 m = GetObjectToWorldMatrix();
        pos = m._m03_m13_m23; scale = m._m11; species = m._m10;   // a far tree's species (TreeCullJob.Put); a tree only turns about its stem
        yaw = atan2(m._m02, m._m22);
        tintSnow = float4(Hash21(pos.xz), saturate((pos.y - _TreeSnowLine + 150) / 150), 0, 0);   // same rule as ScatterJob
        #endif
        if (_FarKind >= 0) species = _FarKind;
        TreeKind kind = KindOf(species);
        float4 fadeAt = _Billboard > 0.5 && _FarKind < 0 ? _FarLod[(uint)clamp(species + 0.5, 0, 15.5)] : _LodFade;
        tintSnow.zw = RallyStandNoise(pos.xz) * 2 - 1;
        // TreeLod.KeepRange: the share of the dither this bucket keeps at the tree's distance (the cull's distance, same position).
        // TreeLod.LodDistance: the switches go by the distance over the tree's size, the impostor's fade-out by the distance itself.
        float d = distance(pos, _WorldSpaceCameraPos), dl = d / clamp(scale, 0.45, 1);
        float bandLo = max(8.0, 0.1 * fadeAt.x), bandHi = max(8.0, 0.1 * fadeAt.y);
        fade = float4(fadeAt.x < 0 ? 0 : saturate((fadeAt.x - dl) / bandLo), saturate((fadeAt.y - (_Billboard > 0.5 ? d : dl)) / bandHi), 0, 0);
        fade.y *= saturate((KeepShare(d) - frac(yaw * (8 / 6.2831853))) / 0.025);   // TreeLod.Keep: a far tree dissolves at its own distance
        uvB = v.uv;
        float s, c; sincos(yaw, s, c);
        float3 lean;
        // The far quad is 1 x 1: this species' picture on it.
        float3 at = _Billboard > 0.5 ? float3(v.positionOS.x * _FarSize[(uint)clamp(species + 0.5, 0, 15.5)].x, v.positionOS.y * _FarSize[(uint)clamp(species + 0.5, 0, 15.5)].y, 0) : v.positionOS;
        float3 local = TreeShape(kind, at, v.color.g, pos, scale, _Billboard > 0.5, lean) * scale;
        float3 n = v.normalOS;
        float3 tg = v.tangentOS.xyz;
        uv = v.uv;
        if (_Billboard > 0.5)
        {
            float3 toCam = _WorldSpaceCameraPos - pos; toCam.y = 0;
            toCam = normalize(toCam + float3(1e-4, 0, 0));
            float3 right = normalize(cross(float3(0, 1, 0), toCam));
            local = right * local.x + float3(0, local.y, 0);
            n = toCam;
            tg = right;
            // Impostor frames: the view direction in the tree's own frame (frame k was rendered from azimuth k / frames · 2π);
            // the two frames either side of it and the weight of the second (the pixel shader picks one per pixel, dithered).
            float3 viewLocal = RotY(toCam, -s, c);   // inverse yaw
            float az = atan2(viewLocal.x, viewLocal.z);
            float frames = _ImpostorFrames.z;
            float f = az / 6.2831853 * frames;
            float k0 = floor(f);
            fade.z = f - k0;
            float k = fmod(k0 + frames, frames), k1 = fmod(k0 + 1 + frames, frames);
            float col = fmod(k, _ImpostorFrames.x), row = floor(k / _ImpostorFrames.x);
            // The picture's height is twice its width (a frame's shape); a tree lower than that uses the lower part of it.
            float2 size = _FarSize[(uint)clamp(species + 0.5, 0, 15.5)].xy, q = float2(v.uv.x, v.uv.y * size.y / max(2 * size.x, 0.01));
            float sp = _FarLod[(uint)clamp(species + 0.5, 0, 15.5)].z;   // whose picture
            float2 each = float2(0.25, 1 / max(_ImpostorFrames.w, 1)), cell = float2(fmod(sp, 4), _ImpostorFrames.w - 1 - floor(sp / 4)) * each;
            uv = cell + float2((col + q.x) / _ImpostorFrames.x, 1 - (row + 1 - q.y) / _ImpostorFrames.y) * each;
            col = fmod(k1, _ImpostorFrames.x); row = floor(k1 / _ImpostorFrames.x);
            uvB = cell + float2((col + q.x) / _ImpostorFrames.x, 1 - (row + 1 - q.y) / _ImpostorFrames.y) * each;
        }
        else
        {
            local = RotY(local, s, c);
            n = RotY(n, s, c);
            tg = RotY(tg, s, c);
        }
        local += RotY(lean, s, c) * scale;
        // Wind (Crysis-style): the main bend leans the whole tree downwind by (height / tree height)², swinging around the lean;
        // the detail bend flutters the branch tips by their flex weight; both scale with the gust field (Foliage.hlsl), so a
        // gust passes through a stand instead of every tree swaying in step.
        float phase = _Time.y * _WindSpeed + pos.x * 0.11 + pos.z * 0.13;
        float bend = saturate(at.y / max(kind.height, 1));
        float2 wind = RallyTreeWind(pos.xz, kind.gain.w > 0.5 ? RallyLeafOff(pos.y, 0) : 0);   // still in a calm; leaves before branches before trunks
        float amp = wind.x;
        float2 wdir = RallyWindDir(), wside = float2(-wdir.y, wdir.x);
        float2 sway = (wdir * (0.63 + 0.5 * sin(phase)) + wside * 0.35 * cos(phase * 0.7)) * amp;
        local.xz += sway * (_Billboard > 0.5 ? (kind.height > 10 ? 0.35 : 0.12) : _Wind) * bend * bend * scale;
        float flex = _Billboard > 0.5 ? 0 : v.color.g;
        float fl = _Time.y * _WindSpeed * 3.1 + dot(v.positionOS, float3(1.7, 0.9, 1.3)) + pos.x * 0.37;
        local += float3(sin(fl), sin(fl * 1.3) * 0.5, cos(fl * 0.9)) * _Flutter * flex * scale * wind.y;
        positionWS = pos + local;
        positionWS.y += RallyEdgeShift(pos.xz);
        normalWS = n;
        tangentWS = float4(tg, v.tangentOS.w);
    }

    Varyings Vert(Attributes v, uint instanceID : SV_InstanceID)
    {
        Varyings o;
        float species;
        TreeToWorld(v, instanceID, o.positionWS, o.normalWS, o.tangentWS, o.uv, o.tintSnow, o.fade, o.uvB, species);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.color = _Billboard > 0.5 ? float4(1, 0, 1, 1) : v.color; o.fade.w = species;
        return o;
    }

    // Bark: u wraps around the trunk, v runs up it in metres; the two halves of the atlas are blended by color.a.
    void SampleBark(float2 uv, float2 dx, float2 dy, float blend, out float3 albedo, out float3 tn)
    {
        float2 lo = float2(frac(uv.x) * 0.5, uv.y), hi = lo + float2(0.5, 0);
        float2 gx = dx * float2(0.5, 1), gy = dy * float2(0.5, 1);
        float3 a0 = SAMPLE_TEXTURE2D_GRAD(_BarkMap, sampler_BarkMap, lo, gx, gy).rgb;
        float3 a1 = SAMPLE_TEXTURE2D_GRAD(_BarkMap, sampler_BarkMap, hi, gx, gy).rgb;
        float3 n0 = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_BarkNormal, sampler_BarkNormal, lo, gx, gy));
        float3 n1 = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_BarkNormal, sampler_BarkNormal, hi, gx, gy));
        albedo = lerp(a0, a1, blend) * _BarkColor.rgb;
        tn = normalize(lerp(n0, n1, blend));
    }

    // Albedo + alpha and the shading normal for any of the three surfaces (foliage, bark, impostor).
    float4 Surface(Varyings i, float2 uv, out float3 n, out float leaf)
    {
        float4 tex;
        float2 dx = ddx(i.uv), dy = ddy(i.uv);   // before the branches: gradients need uniform control flow (the second impostor
                                                 // frame has the same footprint, so the first frame's gradients serve both)
        float3 nw = normalize(i.normalWS);
        float3 tw = normalize(i.tangentWS.xyz);
        float3 bw = cross(nw, tw) * (i.tangentWS.w < 0 ? -1 : 1);
        if (_Billboard > 0.5)
        {
            tex = SAMPLE_TEXTURE2D_GRAD(_ImpostorMap, sampler_ImpostorMap, uv, dx, dy);
            tex.a = RallyMipAlpha(tex.a, dx, dy, _ImpostorMap_TexelSize.zw);
            float3 fn = SAMPLE_TEXTURE2D_GRAD(_ImpostorNormal, sampler_ImpostorNormal, uv, dx, dy).xyz * 2 - 1;   // x right, y up, z toward the camera
            n = normalize(tw * fn.x + float3(0, fn.y, 0) + nw * fn.z);
            leaf = 1;   // the impostor is mostly crown
            // Its baked bark is orange on pines; mute warm, non-green texels so a distant stand does not read orange.
            float warm = saturate((tex.r - tex.g) * 6);
            tex.rgb = lerp(tex.rgb, dot(tex.rgb, float3(0.3, 0.5, 0.2)) * float3(0.85, 0.8, 0.72), warm * 0.75);
            tex.rgb *= _Color.rgb;
        }
        else if (i.color.b > 0.5)
        {
            tex = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, i.uv, dx, dy);
            tex.a = RallyMipAlpha(tex.a, dx, dy, _BaseMap_TexelSize.zw);
            tex.rgb *= _Color.rgb;
            float3 tn = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_LeafNormal, sampler_LeafNormal, i.uv, dx, dy));
            // Crown normal (baked, pointing out of the crown) bent a little by the needle / leaf detail; not flipped
            // on back faces: a card seen from behind is still on the same side of the crown.
            n = normalize(nw + (tw * tn.x + bw * tn.y) * 0.35);
            leaf = 1;
        }
        else
        {
            float3 tn;
            // Far away the orange upper bark of a pine reads louder than its thin crown: blend toward the grey lower bark.
            float barkFar = saturate((distance(i.positionWS, _WorldSpaceCameraPos) - 50) / 150);
            SampleBark(i.uv, dx, dy, i.color.a * (1 - 0.7 * barkFar), tex.rgb, tn);
            tex.a = 1;
            n = normalize(tw * tn.x + bw * tn.y + nw * tn.z);   // no flip by the face: the stems' triangles are wound inwards, and every stem was lit from behind (black in the sun)
            leaf = 0;
        }
        return tex;
    }

    half4 Frag(Varyings i) : SV_Target
    {
        float3 n; float leaf;
        TreeKind kind = KindOf(i.fade.w);
        float fp = max(length(ddx(i.uv)), length(ddy(i.uv))) * 512 * _LeafCells.x;   // texels per pixel (before any clip)
        float2 uv = PickUV(i);
        float edge = EdgeOn(i);
        float4 tex = Surface(i, uv, n, leaf);
        tex.a *= edge;
        RallyLodClip(i.positionCS.xy, i.fade.xy);
        float bare = SeasonCut(i, kind, uv, tex.a, tex.rgb, fp);   // 1: a bare twig
        float part = LeafPart(i, tex.rgb) * (1 - bare);
        tex.rgb *= lerp(1, kind.gain.rgb, part);
        // Berries (rowan): red from August, green before; the autumn colour leaves them alone.
        float berry = Berry(tex.rgb, kind);
        tex.rgb = lerp(tex.rgb, dot(tex.rgb, 0.4) * float3(0.55, 0.75, 0.22), berry * (1 - BerriesRed(i.positionWS.y)));
        part *= 1 - berry;
        // Per-instance variation: hue (yellower ↔ bluer green) and brightness, mostly on the foliage; a stand shade on top
        // (the same over a few hundred metres: a slope of older, darker spruce, a paler birch stand), then the crown's core
        // darker and a little bluer (vertex AO).
        float t = i.tintSnow.x - 0.5;
        float3 hue = 1 + float3(0.10, 0.02, -0.12) * t * 2 * leaf + t * 2 * _TintVariation * (0.4 + 0.6 * leaf);
        hue *= 1 + (float3(0.07, 0.03, -0.06) * i.tintSnow.z + 0.09 * i.tintSnow.w) * leaf;
        float3 albedo = tex.rgb * hue;
        albedo *= lerp(float3(0.86, 0.89, 0.93), 1, saturate(i.color.r * 1.6 - 0.4) * leaf + (1 - leaf));
        // Leaf season (LeafSeason.hlsl), deciduous foliage only: autumn yellow per tree a few days apart, spring's fresh green.
        float season = 0;
        UNITY_BRANCH if (kind.gain.w > 0.5 && _LeafSeason.w > 0)
        {
            season = RallyLeafColour(i.positionWS.y, t * 0.3 + kind.autumn.w) * part;
            float lum = dot(albedo, float3(0.3, 0.55, 0.15));
            float3 autumnC = lerp(kind.autumn.rgb, float3(0.70, 0.12, 0.04), kind.shape3.y * saturate(frac(i.tintSnow.x * 3.7) * 1.6 - 0.3));   // aspen / rowan red per tree
            float3 autumn = autumnC * clamp(lum * 6, 0.3, 0.75) * (0.8 + 0.4 * i.tintSnow.x);   // _AutumnColor is linear (SetColor); leaf detail kept, never washed out
            float3 spring = albedo * float3(1.12, 1.18, 0.78) + float3(0.015, 0.02, 0);
            albedo = lerp(albedo, _LeafSeason.z > 0.5 ? autumn : spring, season);
        }
        albedo = lerp(albedo, float3(0.11, 0.07, 0.06) * (0.85 + 0.3 * i.tintSnow.x), bare);   // season: bare twigs, dark red-brown (linear; was 0.34 / 0.25 / 0.23 on leaf-shaped texels: pale pink 'blossom' in sun)
        float3 through = lerp(_TranslucencyColor.rgb * tex.rgb, albedo * float3(1.1, 1.0, 0.6), season) * (1 - bare);   // light through the leaves (none through bare twigs)
        // Snow on the crowns (SnowSeason.hlsl RallyTreeSnow, Core/TreeWinter.SnowLoad): where the ground is white, spruce and pine
        // carry it on the upper side of the crown (the crown normal) and its outer skin (vertex AO), in lumps per texel with the
        // dark needles showing between them; bare birch twigs and branches a dusting. Above the snow line (tintSnow.y) the upper
        // faces as before. (The spruce's crown normal leans only ~25 degrees up everywhere, so the normal alone whitened it all.)
        // 2026-12-12 (owner: heavy snow on spruce and pine in proper winter): a full load on the conifers, ±25 % per tree, in
        // clumps of two sizes (24 and 64 per card) thick on the upper side, the dark needles under the branches; birches a dusting.
        float lumps = 0.6 * Hash21(floor(uv * 24) + 0.5) + 0.4 * Hash21(floor(uv * 64) + 3.7);
        float skin = _Billboard > 0.5 ? 0.15 : i.color.r - 0.7;
        float load = RallyTreeSnow(i.positionWS.y) * (kind.gain.w > 0.5 ? 0.45 : 1.0) * (0.75 + 0.5 * frac(i.tintSnow.x * 13.7));
        float snow = max(i.tintSnow.y * saturate(n.y * 1.6 - 0.2), saturate(load * 1.2) * saturate((n.y * 1.8 - 0.4 + (lumps - 0.5) * 1.1 + skin) * 2.5));
        albedo = lerp(albedo, _SnowColor.rgb * (0.88 + 0.12 * lumps), snow);
        float ao = i.color.r;
        Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
        float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
        float ndl = dot(n, light.direction);
        // Foliage scatters light: wrapped diffuse (the far side of a crown is not black) plus light seen through
        // the leaves when the sun is behind them. Bark: plain Lambert.
        float diffuse = leaf > 0.5 ? saturate(ndl * 0.6 + 0.4) : saturate(ndl);
        float back = leaf * pow(saturate(dot(V, -light.direction)), 3) * _Translucency * (0.5 + 0.5 * ao);
        float shadow = light.shadowAttenuation;
        UNITY_BRANCH if (_NatureLess < 1.5)
        {
            // The crown's inside in its own shade (vertex AO; the impostors have it baked in), and light through the leaves apart from the light on
            // them: yellow-green, on the side away from the sun and strongest towards it; needles let little through.
            // A stem stands in the open under its crown: only half its baked shade (a birch's was grey-violet). The impostor's bake is a little lighter than the crowns before it.
            ao = _Billboard > 0.5 ? 0.82 * ao : leaf > 0.5 ? lerp(0.42, 1.04, smoothstep(0.35, 1, ao)) : 0.5 + 0.5 * ao;
            back = leaf * (0.75 * pow(saturate(dot(V, -light.direction)), 3) + 0.2 * saturate(-ndl)) * (0.4 + 0.6 * ao) * (kind.gain.w > 0.5 ? 1.5 : 0.5);
            through = tex.rgb * lerp(float3(1.45, 1.25, 0.35), 1, season) * (1 - bare);
        }
        // A crown shadows itself in the shadow map, but light still scatters through the needles: foliage keeps part
        // of the sun in its own shadow, and the light seen through a backlit crown is only half blocked by it.
        float leafShadow = leaf > 0.5 ? lerp(0.3, 1, shadow) : shadow;
        float3 ambient = lerp(_TreeAmbientDown.rgb, _TreeAmbientUp.rgb, n.y * 0.5 + 0.5) * (1 + 0.6 * leaf);
        ambient = lerp(ambient, dot(ambient, float3(0.2126, 0.7152, 0.0722)) * float3(0.78, 0.95, 1.30), 0.6 * snow * (1 - _RallySnowLite));   // snow in shade: sky-blue, not grey (RallySnowLight)
        float3 color = albedo * (light.color * diffuse * leafShadow * (0.55 + 0.45 * ao) + ambient * ao + RallyAdditionalLights(i.positionWS, n, i.positionCS) * ao)
                     + through * light.color * back * lerp(0.5, 1, shadow) * (1 - snow);
        color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
        color = RallyHeightFog(color, i.positionWS);
        return half4(color, 1);
    }

    float3 _LightDirection;
    Varyings ShadowVert(Attributes v, uint instanceID : SV_InstanceID)
    {
        Varyings o;
        float species;
        TreeToWorld(v, instanceID, o.positionWS, o.normalWS, o.tangentWS, o.uv, o.tintSnow, o.fade, o.uvB, species);
        o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
        o.color = _Billboard > 0.5 ? float4(1, 0, 1, 1) : v.color; o.fade.w = species;
        return o;
    }
    // Depth and shadow: the colour pass's cuts (LOD dither, the same impostor frame, alpha with the mip scale, bare leaves, twigs).
    void Cut(Varyings i, float edge)
    {
        float2 dx = ddx(i.uv), dy = ddy(i.uv);
        float fp = max(length(dx), length(dy)) * 512 * _LeafCells.x;
        float2 uv = PickUV(i);
        float4 imp = SAMPLE_TEXTURE2D_GRAD(_ImpostorMap, sampler_ImpostorMap, uv, dx, dy), card = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, i.uv, dx, dy);
        float a = _Billboard > 0.5 ? RallyMipAlpha(imp.a, dx, dy, _ImpostorMap_TexelSize.zw) : i.color.b > 0.5 ? RallyMipAlpha(card.a, dx, dy, _BaseMap_TexelSize.zw) : 1;
        RallyLodClip(i.positionCS.xy, i.fade.xy);
        SeasonCut(i, KindOf(i.fade.w), uv, a * edge, _Billboard > 0.5 ? imp.rgb : card.rgb, fp);
    }
    half4 ClipFrag(Varyings i) : SV_Target { Cut(i, 1); return 0; }          // shadow
    half4 DepthFrag(Varyings i) : SV_Target { Cut(i, EdgeOn(i)); return 0; }
    ENDHLSL

    // Compute-class GPUs (WebGPU, D3D, Vulkan, Metal, GL core): indirect draw from Scatter.compute's visible list.
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        Cull Off
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma exclude_renderers gles3
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _RALLY_INDIRECT
            #pragma multi_compile_instancing
            // One matrix per tree, not two (TRS with one scale; nothing here reads the inverse): half the instance data and the batches on WebGL 2 (2026-12-23).
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap nolodfade
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma exclude_renderers gles3
            #pragma vertex ShadowVert
            #pragma fragment ClipFrag
            #pragma multi_compile _ _RALLY_INDIRECT
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap nolodfade
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma exclude_renderers gles3
            #pragma vertex Vert
            #pragma fragment DepthFrag
            #pragma multi_compile _ _RALLY_INDIRECT
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap nolodfade
            ENDHLSL
        }
    }

    // GLES 3.0 / WebGL 2: RenderMeshInstanced from VegetationRenderer's CPU-culled matrices, no buffer.
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" }
        Cull Off
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap nolodfade
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment ClipFrag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap nolodfade
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #pragma instancing_options assumeuniformscaling nolightprobe nolightmap nolodfade
            ENDHLSL
        }
    }
}
