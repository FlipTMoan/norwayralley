// Lit garden spruces of the Christmas season (World/ChristmasDecor, plan_20261211_christmas_lights): one mesh per tile, a few
// 2–4 m spruces built of whorl skirts. The mesh carries no final ground height: each vertex is put on the drawn ground at its
// tree's foot (UV1.xy, TerrainGround.hlsl, as Rally/Verge does), so trees follow carves and fine tiles.
// UV0 = (arc metres round the crown, metres up the tree, part: 0 crown / 0.5 crown underside / 1 trunk, height over the ground);
// UV1 = (foot x, z tile-local, seed 0..1, multicolour). Global _Xmas = (season amount, darkness) (SkyAndTime, Core/ChristmasSeason):
// a tree stands while its seed is under the season's amount (collapsed to a point otherwise) and its string lights burn once the
// darkness passes its own timer point. The bulbs are drawn here, not modelled: a jittered grid over the outer skirts, each bulb a
// small Gaussian that widens with the pixel and keeps its energy, turning into an even glow far away (no shimmer); a slow,
// slight twinkle per bulb; warm white, or red/green/blue/amber on a quarter of the trees. Target 3.5 (WebGL 2 / WebGPU).
Shader "Rally/GardenSpruce"
{
    Properties { }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "../../Shaders/TerrainGround.hlsl"
    #include "../../Shaders/SnowSeason.hlsl"

    float4 _Xmas;
    struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 uv : TEXCOORD0; float4 root : TEXCOORD1; };
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float3 normalWS : TEXCOORD1;
        float4 uv : TEXCOORD2;
        float4 extra : TEXCOORD3;   // seed, multicolour, ground height, fog factor
    };

    float Hash12(float2 p) { float3 p3 = frac(p.xyx * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }

    void SpruceToWorld(Attributes v, out float3 positionWS, out float3 normalWS, out float ground)
    {
        float3 rootWS = TransformObjectToWorld(float3(v.root.x, 0, v.root.y));
        float3 p = TransformObjectToWorld(v.positionOS);
        float found;
        float g = GroundHeight(rootWS.xz, found);
        ground = found > 0.5 ? g : p.y - v.uv.w;
        float keep = step(v.root.z, _Xmas.x - 1e-4);   // up in the season (by its seed: more through Advent, fewer after Epiphany)
        positionWS = lerp(float3(rootWS.x, ground - 1, rootWS.z), float3(p.x, ground + v.uv.w, p.z), keep);
        normalWS = TransformObjectToWorldNormal(v.normalOS);
    }

    Varyings Vert(Attributes v)
    {
        Varyings o;
        float ground;
        SpruceToWorld(v, o.positionWS, o.normalWS, ground);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.uv = v.uv;
        o.extra = float4(v.root.z, v.root.w, ground, ComputeFogFactor(o.positionCS.z));
        return o;
    }

    float3 _LightDirection;
    Varyings ShadowVert(Attributes v)
    {
        Varyings o;
        float ground;
        SpruceToWorld(v, o.positionWS, o.normalWS, ground);
        o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
        #if UNITY_REVERSED_Z
        o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
        #else
        o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
        #endif
        o.uv = 0; o.extra = 0;
        return o;
    }
    half4 NullFrag(Varyings i) : SV_Target { return 0; }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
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
            #include "../../Shaders/AdditionalLights.hlsl"

            half4 Frag(Varyings i) : SV_Target
            {
                float part = i.uv.z, seed = i.extra.x, ground = i.extra.z;
                float2 a = i.uv.xy;
                float px = max(length(fwidth(a)), 1e-4);   // before any branch
                float3 n = normalize(i.normalWS);
                // Needles: dark spruce green with a little tone per tuft; the underside of each whorl in its own shade; the trunk.
                float3 albedo = float3(0.04, 0.08, 0.045) * (0.8 + 0.4 * Hash12(floor(a * float2(5, 6)) + seed * 37));
                if (part > 0.25 && part < 0.75) albedo *= 0.45;
                if (part > 0.75) albedo = float3(0.09, 0.065, 0.045);
                // Under snow cover a little snow lies on the flattest tufts only (the skirts stay green: a white cone read as no spruce at all).
                float snow = RallySnowCover(ground) * 0.45 * saturate(n.y * 4 - 3) * step(0.55, Hash12(floor(a * float2(4, 5)) + seed * 13)) * step(part, 0.25);
                albedo = lerp(albedo, float3(0.8, 0.82, 0.86), snow * 0.85);
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float diffuse = saturate(dot(n, light.direction) * 0.6 + 0.4);
                float ao = lerp(0.6, 1.0, saturate(a.y / 1.5));
                float3 color = albedo * (light.color * diffuse * light.shadowAttenuation + SampleSH(n) * ao + RallyAdditionalLights(i.positionWS, n, i.positionCS) * ao);
                // String lights on the outer skirts, once the dusk passes this tree's timer point.
                float on = step(frac(seed * 17.3) * 0.8 + 0.05, _Xmas.y);
                if (part < 0.25 && on > 0)
                {
                    const float2 cell = float2(0.26, 0.2);
                    float row = floor(a.y / cell.y);
                    float2 g = float2(a.x / cell.x + row * 0.37, a.y / cell.y);   // rows shifted: the string winds round
                    float2 c = floor(g);
                    float h1 = Hash12(c + seed * 91.0), h2 = Hash12(c.yx + 7.7 + seed * 53.0);
                    float2 d = (g - (c + 0.5 + (float2(h1, h2) - 0.5) * 0.6)) * cell;   // metres to this cell's bulb
                    float sig = max(0.016, px * 0.6), k = (0.016 / sig) * (0.016 / sig);
                    float e = exp(-dot(d, d) / (sig * sig)) * k;
                    e = lerp(e, 3.14159 * 0.016 * 0.016 / (cell.x * cell.y), saturate(px / cell.y * 1.5 - 0.5));   // under a few pixels: the even glow
                    float tw = 0.85 + 0.15 * sin(_Time.y * (1.3 + 2.0 * h1) + 6.283 * h2);
                    float3 col = float3(1.0, 0.66, 0.32);
                    if (i.extra.y > 0.5)
                    {
                        float hc = Hash12(c + 3.3 + seed * 11.0);
                        col = hc < 0.22 ? float3(1.0, 0.08, 0.05) : hc < 0.44 ? float3(0.1, 1.0, 0.2) : hc < 0.62 ? float3(0.15, 0.3, 1.0) : hc < 0.82 ? float3(1.0, 0.5, 0.05) : col;
                    }
                    color += col * e * tw * 6.0;
                    color += albedo * float3(1.0, 0.7, 0.4) * 1.5;   // the needles round the bulbs catch their light
                }
                color = MixFog(color, i.extra.w);
                return half4(color, 1);
            }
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
            #pragma fragment NullFrag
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
            #pragma fragment NullFrag
            ENDHLSL
        }
    }
}
