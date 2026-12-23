// Flagpoles in house yards and the Norwegian flag on flag days (World/Flagpoles, Core/FlagDays, plan_20261212_flagpoles): one mesh
// per tile. Like Rally/GardenSpruce, each vertex is put on the drawn ground at its pole's foot (UV1.xy, TerrainGround.hlsl), so
// poles follow carves and fine tiles.
// UV0 = (u, v, part: 0 pole / 1 knob / 2 flag, height over the ground); UV1 = (foot x, z tile-local, seed 0..1, flag length m).
// The flag's vertices all sit at the pole's top; the vertex shader lays the cloth out from (u, v): u from the hoist (at the pole) to
// the fly, v from the top down, 22:16. It flies downwind in the gust field (Foliage.hlsl RallyGust, _RallyWind): in a breeze nearly
// level, in a calm hanging still ~40° down (never limp: folded along the pole it reads as no flag); a travelling wave from the hoist to the fly. With the global _FlagUp = 0 (no flag day, or outside
// the flag hours) it collapses to a point: the pole is bare. The cross is drawn from u, v (6:1:2:1:12 lengthwise, 6:1:2:1:6 across),
// anti-aliased by its screen-space width. Target 3.5 (WebGL 2 / WebGPU).
Shader "Rally/Flagpole"
{
    Properties { }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "../../Shaders/TerrainGround.hlsl"
    #include "../../Shaders/Foliage.hlsl"

    float _FlagUp;
    struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 uv : TEXCOORD0; float4 root : TEXCOORD1; };
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float3 positionWS : TEXCOORD0;
        float3 normalWS : TEXCOORD1;
        float4 uv : TEXCOORD2;
        float fog : TEXCOORD3;
    };

    void PoleToWorld(Attributes v, out float3 positionWS, out float3 normalWS)
    {
        float3 rootWS = TransformObjectToWorld(float3(v.root.x, 0, v.root.y));
        float3 p = TransformObjectToWorld(v.positionOS);
        float found;
        float g = GroundHeight(rootWS.xz, found);
        float ground = found > 0.5 ? g : p.y - v.uv.w;
        positionWS = float3(p.x, ground + v.uv.w, p.z);
        normalWS = TransformObjectToWorldNormal(v.normalOS);
        if (v.uv.z > 1.5)
        {
            // The flag: L long, 16/22 L high, hoisted at the top.
            float L = v.root.w, Hf = L * (16.0 / 22.0), u = v.uv.x, w = v.uv.y, seed = v.root.z;
            float3 top = float3(rootWS.x, positionWS.y, rootWS.z);
            float2 wd = RallyWindDir();
            float u10 = _RallyWind.z > 0 ? RallyWindLocal(RallyGust(rootWS.xz)) : 4;   // the wind at the pole (m/s)
            float move = smoothstep(0.6, 3.5, u10);                                // the cloth hangs still in a calm
            float lift = saturate(0.45 + 0.55 * saturate((u10 - 0.6) / 7));        // 0.45 calm … 1 a fresh breeze (level); never quite limp, or
                                                                                   // the cloth folds to a sliver along the pole and reads as no flag
            float ang = (1 - lift) * 1.25;                                         // the fly's droop below level (rad)
            float3 fly = float3(wd.x * cos(ang), -sin(ang), wd.y * cos(ang));
            float3 side = normalize(float3(-wd.y, 0, wd.x));
            float k = 6.5, phase = u * k + w * 1.2 - _Time.y * 7 + seed * 6.283;   // one speed: speed x time would jump with every gust
            float fold = u * 9 + w * 2 + seed * 9;                                  // the slack cloth's standing folds
            float amp = L * (0.04 + 0.07 * lift) * move * (0.25 + u);                     // the wave grows toward the fly
            float slack = 0.035 * L * (1 - move);
            float wave = sin(phase) * amp + sin(fold) * slack, dWave = cos(phase) * amp * k + sin(phase) * L * (0.04 + 0.07 * lift) * move + cos(fold) * slack * 9;
            float3 q = top + float3(0, -w * Hf, 0) + fly * (u * L * (1 - 0.06 * (1 + sin(phase) * move) * lift)) + side * wave;
            q.y -= u * u * (1 - lift) * 0.15 * L;                                    // the slack fly sags a little more
            float3 du = fly * L + side * dWave, dv = float3(0, -Hf, 0) + side * cos(phase) * amp * 1.2;
            float up = step(0.5, _FlagUp);
            positionWS = lerp(top, q, up);
            normalWS = normalize(cross(dv, du));
        }
    }

    Varyings Vert(Attributes v)
    {
        Varyings o;
        PoleToWorld(v, o.positionWS, o.normalWS);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.uv = v.uv;
        o.fog = ComputeFogFactor(o.positionCS.z);
        return o;
    }

    float3 _LightDirection;
    Varyings ShadowVert(Attributes v)
    {
        Varyings o;
        PoleToWorld(v, o.positionWS, o.normalWS);
        o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
        #if UNITY_REVERSED_Z
        o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
        #else
        o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
        #endif
        o.uv = 0; o.fog = 0;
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
            Cull Off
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

            half4 Frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                float part = i.uv.z;
                // The cross's distance in flag units (22 × 16): before any branch (fwidth).
                float2 f = i.uv.xy * float2(22, 16);
                float c = min(abs(f.x - 8), abs(f.y - 8));
                float aa = max(fwidth(c), 1e-3);
                float3 n = normalize(i.normalWS);
                if (!front) n = -n;
                float3 albedo = float3(0.78, 0.78, 0.76);                                // white paint (pole)
                if (part > 0.5 && part < 1.5) albedo = float3(0.62, 0.42, 0.12);         // the gilded knob
                if (part > 1.5)
                {
                    // Red #BA0C2F, white, blue #00205B (linear).
                    const float3 red = float3(0.49, 0.0037, 0.028), white = float3(0.86, 0.86, 0.86), blue = float3(0.0, 0.0144, 0.104);
                    float b = 1 - smoothstep(1 - aa, 1 + aa, c), wt = 1 - smoothstep(2 - aa, 2 + aa, c);
                    albedo = lerp(lerp(red, white, wt), blue, b);
                }
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float ndl = dot(n, light.direction);
                float diffuse = part > 1.5 ? saturate(ndl) * 0.8 + saturate(-ndl) * 0.35 + 0.15   // thin cloth: some light through
                                           : saturate(ndl * 0.7 + 0.3);
                float3 color = albedo * (light.color * diffuse * light.shadowAttenuation + SampleSH(n) + RallyAdditionalLights(i.positionWS, n, i.positionCS));
                color = MixFog(color, i.fog);
                return half4(color, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Off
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
            ZWrite On ColorMask R Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment NullFrag
            ENDHLSL
        }
    }
}
