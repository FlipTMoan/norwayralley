// Road-verge plants for URP (VergeLayer / VergeMesh): alpha-cut cards from the procedural atlas (Editor/VergeTextures).
// The mesh carries no ground height: each vertex has its plant's root (UV1, object-local xz) and is put on the drawn ground
// there (TerrainGround.hlsl, the clipmap's own lookup), so plants follow re-carves and fine tiles without a rebuild.
// UV0 = (atlas u, v, height fraction, fade rank); colour = tint (a = 1 herb, 0 bush, 0.5 juniper). One mesh holds a cell's herbs and
// bushes; with distance they thin out by rank between _Fade.xy (herbs) or _Fade.zw (bushes) and shrink into the ground
// before they go (no popping). The shadow pass collapses the herbs (only bushes cast). Wind bends the tops; herbs are
// lit with up-leaning normals and a wrapped diffuse, bushes like a volume; light through the leaves when backlit; snow on
// top above the snow line (_VergeSnowLine, set by VergeLayer; the trees' rule). Target 3.5 (texture arrays, no SSBOs): the one SubShader runs on
// GLES 3.0 / WebGL 2. The cut-out alpha grows a little with the mip level (Foliage.hlsl), the same in every pass.
Shader "Rally/Verge"
{
    Properties
    {
        _BaseMap ("Atlas (A = cutout)", 2D) = "white" {}
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.45
        _Fade ("Fade start, end (m): herbs xy, bushes zw", Vector) = (58, 130, 182, 260)
        _Wind ("Wind sway (m at the top)", Float) = 0.08
        _WindSpeed ("Wind speed", Float) = 1.6
        _Translucency ("Back light through the leaves", Range(0, 2)) = 0.5
        _SnowColor ("Snow", Color) = (0.92, 0.94, 0.97, 1)
    }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "../../Shaders/TerrainGround.hlsl"
    #include "../../Shaders/SnowSeason.hlsl"
    #include "../../Shaders/AdditionalLights.hlsl"
    #include "../../Shaders/Foliage.hlsl"
    #include "../../Shaders/LeafSeason.hlsl"
    #include "../../Shaders/GroundTone.hlsl"

    TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
    float _VergeSnowLine;
    float _NatureLess;   // Core/NatureLook: 0 all, 1 without the ground's hue and slope, 2 the light before 2026-12-26
    CBUFFER_START(UnityPerMaterial)
    float4 _BaseMap_ST, _Fade, _SnowColor, _BaseMap_TexelSize;
    float _Cutoff, _Wind, _WindSpeed, _Translucency;
    CBUFFER_END

    struct Attributes
    {
        float3 positionOS : POSITION;      // shares of VERGE_SPAN metres, as root (VergeMesh.Span): Unpack
        float3 normalOS : NORMAL;
        float4 uv : TEXCOORD0;
        float2 root : TEXCOORD1;
        float4 color : COLOR;
    };
    #define VERGE_SPAN 128.0
    void Unpack(inout Attributes v) { v.positionOS *= VERGE_SPAN; v.root *= VERGE_SPAN; }
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float3 normalWS : TEXCOORD1;
        float4 uv : TEXCOORD2;      // atlas uv, height fraction, 1 herb / 0 bush
        float4 color : TEXCOORD3;   // tint, snow
        float4 ground : TEXCOORD4;  // the ground's colour at the root, how far the plant takes it (0: not at all)
        float3 groundN : TEXCOORD5; // the ground's slope at the root
    };

    float Hash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }

    void VergeToWorld(Attributes v, out float3 positionWS, out float3 normalWS, float herbScale = 1)
    {
        bool herb = v.color.a > 0.75;
        float2 fade = herb ? _Fade.xy : _Fade.zw;
        float3 rootWS = TransformObjectToWorld(float3(v.root.x, 0, v.root.y));
        float found;
        float ground = GroundHeight(rootWS.xz, found);
        float3 off = v.positionOS - float3(v.root.x, 0, v.root.y);   // card offset, y = height over the ground
        float dist = distance(rootWS.xz, _WorldSpaceCameraPos.xz);
        float density = saturate((fade.y - dist) / max(fade.y - fade.x, 1));
        float keep = saturate((density - v.uv.w) * 6) * found * (herb ? herbScale : 1);       // thinned by rank, shrinking before it goes
        // Season (SnowSeason.hlsl): where the ground under its root is white (the terrain's own patch rule, RallySnowPatch:
        // its slope from two more height reads while the cover is patchy; the sky visibility taken a little low, so a plant
        // goes rather than stands on snow) the herb, the grass sward and the juniper are gone; while dormant (late autumn,
        // early spring) every second herb is. The deciduous bushes and saplings lose their leaves with the trees (Frag /
        // ClipFrag VergeCut: LeafSeason.hlsl RallyLeafOff, Core/TreeWinter) and show bare twigs above the snow.
        float gone = RallyLeafless(ground) * 0.5, cover = RallySnowCover(ground);
        UNITY_BRANCH if (cover > 0.001 && v.color.a >= 0.25)
        {
            float3 gn = float3(0, 1, 0);
            if (cover < 0.85)
            {
                float f2;
                gn = normalize(float3(ground - GroundHeight(rootWS.xz + float2(1.5, 0), f2), 1.5, ground - GroundHeight(rootWS.xz + float2(0, 1.5), f2)));
            }
            float2 q = rootWS.xz + _VergeOrigin.xy;
            q -= floor(q / 8192.0) * 8192.0;
            float wet;
            gone = max(gone, RallySnowPatch(cover, q, gn, 0.75, dist, wet) * 1.1);
        }
        if (v.color.a < 0.25) gone = 0;   // deciduous bushes stay, bare (twigs, VergeCut) and above the snow
        keep *= saturate((Hash21(rootWS.xz * 0.37) - gone) * 20);
        float bend = v.uv.z * v.uv.z;
        float phase = _Time.y * _WindSpeed + rootWS.x * 0.21 + rootWS.z * 0.17;
        float amp = RallyWindAmp(rootWS.xz);
        float2 wdir = RallyWindDir(), wside = float2(-wdir.y, wdir.x);
        float2 sway = (wdir * (0.54 + 0.6 * sin(phase)) + wside * 0.6 * cos(phase * 0.8)) * amp;   // the same gusts as the trees
        off.xz += sway * _Wind * (herb ? 1 : 0.6) * bend * (0.5 + off.y);
        // The car: plants within its capsule lean away from it and are pressed down (herbs fully, bushes a little).
        float2 away;
        float push = RallyCarPush(float3(rootWS.x, ground, rootWS.z), away) * (herb ? 1 : 0.35);
        off.xz += away * push * (0.25 + off.y) * 0.9 * v.uv.z;
        off.y *= 1 - 0.65 * push * v.uv.z;
        positionWS = float3(rootWS.x, ground, rootWS.z) + off * keep;
        UNITY_BRANCH if (_NatureLess < 0.5 && herb && dist < 60)   // both ends of a card on the ground, not one in the air and one in the bank
        {
            float f3, at = GroundHeight(rootWS.xz + (v.positionOS.xz - v.root) * keep, f3);
            positionWS.y += clamp(at - ground, -0.4, 0.4) * f3 * saturate((60 - dist) / 15);
        }
        normalWS = TransformObjectToWorldNormal(v.normalOS);
    }

    // An anti-aliased line: the share of a pixel (fp wide) covered by a line of half-width w at distance d.
    float VergeLine(float d, float w, float fp)
    {
        float we = max(w, 0.5 * fp);
        return saturate((we - d) / max(fp, 1e-4) + 0.5) * (w / we);
    }

    // Bare twigs of a deciduous bush card (2026-12-11; card space: x across -0.5..0.5, y up 0..1): a fan of 7 stems from the
    // root over +-63 degrees and 13 finer twigs between them from 35 % out, so an open, airy crown rather than a filled ball;
    // fp = card units per pixel (anti-aliased close up, a thin haze of the twigs' density far away).
    float BushTwigs(float2 p, float fp)
    {
        float2 q = p + float2(0, 0.03);
        float r = length(q), a = atan2(q.x, q.y);
        const float spread = 1.1;
        float k = clamp(round((a / spread * 0.5 + 0.5) * 6), 0, 6);
        float ak = (k / 3 - 1) * spread + (Hash21(float2(k, 3.1)) - 0.5) * 0.15;
        float twig = r < 0.75 + 0.22 * Hash21(float2(k, 7.7)) ? VergeLine(abs(a - ak) * r, lerp(0.014, 0.006, saturate(r)), fp) : 0;
        float k2 = clamp(round((a / spread * 0.5 + 0.5) * 12), 0, 12);
        float a2 = (k2 / 6 - 1) * spread + (Hash21(float2(k2, 5.3)) - 0.5) * 0.2;
        if (r > 0.35 && r < 0.6 + 0.35 * Hash21(float2(k2, 9.1)))
            twig = max(twig, VergeLine(abs(a - a2) * r, 0.004, fp));
        return max(twig, 0.1 * saturate((fp - 0.01) / 0.03) * (r < 0.85 ? 1 : 0));
    }

    // Leaves and twigs (every pass): herbs and the juniper cut by the atlas alpha; a deciduous bush loses its leaves by
    // RallyLeafOff (per texel, so they go one by one) and shows BushTwigs where they were. Returns 1 for a twig pixel.
    float VergeCut(Varyings i, float alpha, float2 cp, float cfp)
    {
        float twig = 0;
        UNITY_BRANCH if (i.uv.w < 0.25)
        {
            float off = RallyLeafOff(i.positionWS.y, (Hash21(floor(i.positionWS.xz / 3.2)) - 0.5) * 0.3);
            bool gone = Hash21(floor(i.uv.xy * 1024)) < off;
            if (alpha < _Cutoff || gone)
            {
                float cover = off > 0 ? BushTwigs(cp, cfp) * saturate(off * 2) : 0;
                twig = cover > RallyDither(i.positionCS.yx + 11.3) ? 1 : 0;
                clip(twig - 0.5);
            }
        }
        else
        {
            // Every blade starts at its own height (a few centimetres): no straight cut where a card meets the ground.
            // The grasses' own cards (the first half of the atlas's top row) also lose blades towards their ends, each clump other ones: a tuft, not a cut-out
            // strip, where the grass stands thin on gravel.
            if (_NatureLess < 1.5)
            {
                float blade = floor(i.uv.x * 384), clump = round(i.color.r * 255) + round(i.color.g * 255) * 0.37,   // (whole steps: the interpolated tint differs from pixel to pixel and dotted the blades)
                      foot = Hash21(float2(blade, clump)), end = i.uv.x < 0.5 && i.uv.y > 0.875 ? smoothstep(0.15, 0.5, abs(cp.x)) : 0;
                if (i.uv.z < 0.4 * foot * foot || Hash21(float2(blade, clump + 7.3)) < 0.85 * end) alpha = 0;
            }
            clip(alpha - _Cutoff);
        }
        return twig;
    }

    Varyings Vert(Attributes v)
    {
        Unpack(v);
        Varyings o;
        VergeToWorld(v, o.positionWS, o.normalWS);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.uv = float4(v.uv.xyz, v.color.a);
        o.color = float4(v.color.rgb, saturate((o.positionWS.y - _VergeSnowLine + 150) / 150));
        o.ground = 0; o.groundN = float3(0, 1, 0);
        UNITY_BRANCH if (_NatureLess < 0.5 && v.color.a > 0.75)
        {
            float2 at = TransformObjectToWorld(float3(v.root.x, 0, v.root.y)).xz;
            float f, h = GroundHeight(at, f);
            o.groundN = normalize(float3(h - GroundHeight(at + float2(2, 0), f), 2, h - GroundHeight(at + float2(0, 2), f)));
            o.ground = float4(RallyGroundTone(at, h) * RallySwardGraze(normalize(_WorldSpaceCameraPos - o.positionWS).y), lerp(0.45, 0.85, smoothstep(4, 80, distance(at, _WorldSpaceCameraPos.xz))));
        }
        return o;
    }

    half4 Frag(Varyings i) : SV_Target
    {
        float2 dx = ddx(i.uv.xy), dy = ddy(i.uv.xy);   // before the clip (derivatives next to discarded pixels are undefined)
        float2 cp = float2(frac(i.uv.x * 8) - 0.5, i.uv.z);   // card space (VergeMesh: 8 atlas cells a row)
        float cfp = max(length(float2(dx.x * 8, ddx(i.uv.z))), length(float2(dy.x * 8, ddy(i.uv.z))));
        float4 tex = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, i.uv.xy, dx, dy);
        float twig = VergeCut(i, RallyMipAlpha(tex.a, dx, dy, _BaseMap_TexelSize.zw), cp, cfp);
        float3 n = normalize(i.normalWS);
        float3 albedo = tex.rgb * i.color.rgb;
        // Leaves and blades (not petals) take the hue of the ground they stand on and keep their own light and dark (0.105: the atlas blades' mean).
        float top = max(tex.r, max(tex.g, tex.b));
        float petal = saturate(max((top - 0.36) * 8, max(tex.b - tex.g, tex.r - 1.5 * tex.g) * 20));
        // Seed heads and straw are green too until late July, then dry one after the other.
        float straw = saturate((tex.r / max(tex.g, 0.01) - 0.92) * 8) * (1 - RallyLateSummer(i.positionWS.y));
        albedo = lerp(albedo, i.ground.rgb * i.color.rgb * dot(tex.rgb, float3(0.2126, 0.7152, 0.0722)) / 0.105, max(i.ground.a, 0.85 * straw * step(0.01, i.ground.a)) * (1 - petal));
        // Bushes turn with the birches' leaf season: autumn yellow-orange, a few days apart per bush (LeafSeason.hlsl).
        float turn = (i.uv.w < 0.25 ? 1 : 0) * _LeafSeason.z * RallyLeafColour(i.positionWS.y, (Hash21(floor(i.positionWS.xz / 3.2)) - 0.5) * 0.3);
        // Dwarf birch and bearberry turn red (their atlas cells: VergeKind 38 and 29, eight a row from the top), the bearberry with the heath it stands on.
        float2 cell = floor(i.uv.xy * 8);
        float dwarf = cell.x == 6 && cell.y == 3 ? 1 : 0, bearberry = cell.x == 5 && cell.y == 4 ? 1 : 0;
        turn = max(turn, bearberry * RallyHeathAutumn(i.positionWS.y));
        albedo = lerp(albedo, lerp(float3(0.55, 0.34, 0.05), float3(0.50, 0.10, 0.04), max(dwarf, bearberry)) * saturate(dot(albedo, float3(0.3, 0.55, 0.15)) * 7), turn * 0.85);
        albedo = lerp(albedo, dot(albedo, float3(0.3, 0.55, 0.15)) * float3(1.3, 1.0, 0.62), RallyLeafless(i.positionWS.y) * (abs(i.uv.w - 0.5) < 0.25 ? 0 : 1));   // dormant: straw (not the juniper)
        albedo = lerp(albedo, float3(0.11, 0.075, 0.065) * i.color.rgb, twig);   // bare twigs, dark red-brown
        float snow = max(i.color.a * saturate(n.y * 1.6 - 0.2), RallyTreeSnow(i.positionWS.y) * 0.4 * twig * saturate(n.y * 2 - 0.4));
        albedo = lerp(albedo, _SnowColor.rgb, snow);
        float ao = lerp(0.55, 1, saturate(i.uv.z * 1.4));            // the base of a clump sits in its own shade
        Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
        float3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
        float diffuse = saturate(dot(n, light.direction) * 0.6 + 0.4);
        float3 glow = float3(0.9, 1.0, 0.6);
        float gain = 1;
        UNITY_BRANCH if (_NatureLess < 1.5)
        {
            // Darker roots (less so far away, where a clump is a pixel or two); far plants lit like the slope they stand on, so the
            // sward ends without an edge; with the sun behind them blades and leaves glow yellow-green, more than they reflect.
            float herb = i.uv.w > 0.75 ? 1 : 0;
            ao = lerp(ao, lerp(0.32, 1.06, smoothstep(0, 0.8, i.uv.z)), herb * (1 - i.ground.a * 0.5));
            diffuse = lerp(diffuse, RallySwardSun(dot(normalize(i.groundN), light.direction)), i.ground.a * 0.8);
            glow = lerp(float3(1.45, 1.25, 0.35), 0.8, petal);
            gain = 1.6;
        }
        float back = pow(saturate(dot(V, -light.direction)), 3) * _Translucency * i.uv.z;
        float shadow = lerp(_NatureLess < 1.5 ? 0.2 : 0.35, 1, light.shadowAttenuation);
        float3 ambient = SampleSH(float3(0, 1, 0));
        float3 color = albedo * (light.color * diffuse * shadow * ao + ambient * ao + RallyAdditionalLights(i.positionWS, n, i.positionCS) * ao)
                     + albedo * light.color * back * gain * glow * light.shadowAttenuation * (1 - snow) * (1 - twig);
        color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
        color = RallyHeightFog(color, i.positionWS);
        return half4(color, 1);
    }

    float3 _LightDirection;
    Varyings ShadowVert(Attributes v)
    {
        Unpack(v);
        Varyings o;
        VergeToWorld(v, o.positionWS, o.normalWS, 0);   // herbs: collapsed, no shadow
        o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
        o.uv = float4(v.uv.xyz, v.color.a); o.color = 0; o.ground = 0; o.groundN = float3(0, 1, 0);
        return o;
    }
    half4 ClipFrag(Varyings i) : SV_Target
    {
        float2 dx = ddx(i.uv.xy), dy = ddy(i.uv.xy);
        float2 cp = float2(frac(i.uv.x * 8) - 0.5, i.uv.z);
        float cfp = max(length(float2(dx.x * 8, ddx(i.uv.z))), length(float2(dy.x * 8, ddy(i.uv.z))));
        VergeCut(i, RallyMipAlpha(SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, i.uv.xy, dx, dy).a, dx, dy, _BaseMap_TexelSize.zw), cp, cfp);
        return 0;
    }
    ENDHLSL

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
            #pragma fragment ClipFrag
            ENDHLSL
        }
    }
}
