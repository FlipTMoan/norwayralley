// The ground of a worked field (World/Farm/FarmLayer.Fields.cs): a shared grid of 48 rows laid on the drawn ground in the vertex shader (TerrainGround.hlsl, as
// the shore), blended over the terrain. The look before and after the work (FieldLook: green, stubble, turned soil, harrowed soil, ripe, straw rows, mown swaths, short
// grass) is picked per pixel by where the machine has been (Field.hlsl). A pixel is pulled a little towards the camera so that the grid's 4–7 m squares do not
// sink into the metre-fine ground between their corners. Under the season's snow it goes, patch by patch as the ground. Target 3.5.
Shader "Rally/Field"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-62" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off ZTest LEqual Cull Back
            Offset -1, -1
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Field.hlsl"

            struct Attributes { float3 positionOS : POSITION; };   // x: 0..1 along the row, z: 0..1 across the rows
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float4 uv : TEXCOORD2; float live : TEXCOORD3; };

            Varyings Vert(Attributes a)
            {
                Varyings o;
                float v = _FieldRows.x + a.positionOS.z * 47 * _FieldRows.y;
                float2 e = FieldEnds(v);
                float u = lerp(e.x, e.y, a.positionOS.x);
                float2 xz = FieldToWorld(float2(u, v));
                float found, f1;
                float h = GroundHeight(xz, found), hx = GroundHeight(xz + float2(2, 0), f1), hz = GroundHeight(xz + float2(0, 2), f1);
                float3 ws = float3(xz.x, h + 0.03, xz.y);
                o.positionWS = ws; o.normalWS = normalize(float3(h - hx, 2, h - hz));
                o.uv = float4(u, v, e);
                float3 to = _WorldSpaceCameraPos - ws; float d = length(to);
                o.positionCS = TransformWorldToHClip(ws + to / max(d, 0.01) * min(0.2 + d * 0.007, d * 0.5));
                o.live = found * saturate((_FieldFade.y - d) / max(_FieldFade.y - _FieldFade.x, 1));
                return o;
            }

            // A look's colour (linear albedo), how much of the ground it covers, and its fine relief across the rows.
            float3 Look(int k, float2 uv, float foot, float n1, float n2, float n3, out float cover, out float relief)
            {
                float w = max(_FieldWork.y, 1.2), v = uv.y - _FieldHead.w;
                float row = floor(v / w), at = frac(v / w) - 0.5, tone = FieldHash(float2(row, _FieldRows.w));   // the machine's passes
                cover = 1; relief = 0;
                if (k == 2)   // turned soil: slices 40 cm wide, dark and moist, each pass a little different
                {
                    relief = sin(v * 15.7 + n3 * 1.5) * saturate(1 - foot * 9) * (0.6 + 0.5 * n2);
                    return lerp(float3(0.070, 0.047, 0.032), float3(0.105, 0.074, 0.052), n1 * 0.6 + tone * 0.4) * (1 + 0.28 * relief) * (0.9 + 0.2 * n2);
                }
                if (k == 3)   // harrowed: finer and drier, the tractor's wheels in it
                {
                    float wheel = smoothstep(0.03, 0.0, abs(abs(at) - 0.22) - 0.03);
                    return lerp(float3(0.135, 0.098, 0.068), float3(0.185, 0.140, 0.100), n1 * 0.7 + tone * 0.3) * (1 - 0.10 * wheel) * (0.92 + 0.16 * n2);
                }
                if (k == 4) return lerp(float3(0.30, 0.215, 0.075), float3(0.36, 0.265, 0.10), n1);   // under the ripe grain
                if (k == 1 || k == 5)
                {
                    // Drilled rows 12.5 cm apart, broken; earth between the straws, paler where the combine's wheels pressed them down.
                    float rows = sin(v * 50.0 + n3 * 2.5) * saturate(1 - foot * 26) * smoothstep(0.15, 0.6, n2);
                    relief = rows * 0.5;
                    float3 c = lerp(float3(0.150, 0.118, 0.070), float3(0.275, 0.225, 0.130), saturate(0.25 + n1 * 0.35 + n3 * 0.45 + rows * 0.35)) * (0.9 + 0.2 * tone);
                    float wheel = smoothstep(0.05, 0.0, abs(abs(at) - 0.30) - 0.03);
                    c = lerp(c, float3(0.285, 0.240, 0.150), wheel * 0.35);
                    c = lerp(c, float3(0.090, 0.115, 0.038), smoothstep(0.45, 0.80, FieldNoise(uv / 9.0 + 3.1) * 0.7 + n3 * 0.3) * (k == 1 ? 0.6 : 0.2));   // weeds and undersown grass
                    if (k == 5)   // the straw in rows behind the combine
                    {
                        float s = smoothstep(0.20, 0.10, abs(at + (n2 - 0.5) * 0.06));
                        c = lerp(c, lerp(float3(0.36, 0.285, 0.130), float3(0.50, 0.405, 0.200), n2), s);
                        relief += (at > 0 ? -1.2 : 1.2) * s * smoothstep(0.02, 0.10, abs(at));
                    }
                    return c;
                }
                float3 g = lerp(float3(0.092, 0.122, 0.036), float3(0.150, 0.170, 0.058), n1 * 0.45 + n3 * 0.25 + tone * 0.3) * (1 + 0.10 * (frac(row * 0.5) * 4 - 1));   // short grass, yellower than the ley, pass by pass
                if (k == 6)
                {
                    float s = smoothstep(0.24, 0.14, abs(at + (n2 - 0.5) * 0.08));
                    g = lerp(g, lerp(float3(0.050, 0.078, 0.020), float3(0.078, 0.108, 0.030), n2), s);
                    relief = (at > 0 ? -1.0 : 1.0) * s * smoothstep(0.02, 0.12, abs(at));
                    return g;
                }
                cover = k == 7 ? 0.8 : 0;
                return g;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 uv = i.uv.xy, e = i.uv.zw, xz = i.positionWS.xz + _VergeOrigin.xy;
                float dist = distance(i.positionWS, _WorldSpaceCameraPos);
                float vMax = _FieldRows.x + 47 * _FieldRows.y;
                float n1 = FieldNoise(xz / 6.3), n2 = FieldNoise(xz / 0.55), n3 = FieldNoise(xz / 1.7 + 5.3);
                float footprint = abs(ddx(uv.y)) + abs(ddy(uv.y));   // furrows finer than a pixel are not drawn
                float2 q = uv + (float2(n3, n2) - 0.5) * 0.5;           // the work's edge is not a ruler's
                float done = FieldDone(q, e);
                float cb, ca, rb, ra;
                float3 b = Look((int)_FieldLook.x, uv, footprint, n1, n2, n3, cb, rb), a = Look((int)_FieldLook.y, uv, footprint, n1, n2, n3, ca, ra);
                if ((int)_FieldLook.x == 0) cb = 0;
                if ((int)_FieldLook.y == 0) ca = 0;
                float3 albedo = lerp(b, a, done);
                float cover = lerp(cb, ca, done), relief = lerp(rb, ra, done);
                float edge = min(min(uv.x - e.x, e.y - uv.x), min(uv.y - _FieldRows.x, vMax - uv.y));
                float alpha = saturate((edge - 0.2 - n3 * 0.9) * 2.2) * cover * _FieldLook.w * i.live;
                float wet;   // the last patches of snow lie on the field as on the ground round it
                alpha *= 1 - max(RallySnowPatch(RallySnowCover(i.positionWS.y), xz, normalize(i.normalWS), 0.97, dist, wet), RallyLineSnow(i.positionWS.y, 0.5, 0));
                clip(alpha - 0.004);
                float2 across = float2(-_FieldAt.w, _FieldAt.z);
                float3 n = normalize(i.normalWS + float3(across.x, 0, across.y) * relief * 0.30 * saturate(1 - footprint * 1.5));
                return half4(FieldLit(albedo, n, i.positionWS, i.positionCS, uv), alpha);
            }
            ENDHLSL
        }
    }
}
