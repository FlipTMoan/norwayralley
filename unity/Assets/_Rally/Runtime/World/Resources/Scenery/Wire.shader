// Wires of fences and power lines (World/Scenery: SceneryMesh.Wires, tasks/plan_20261212_shores.md). Each span is a ribbon
// built in the vertex shader: both ends are put on the drawn ground at their pole's root (TerrainGround.hlsl) plus their
// height, the point at t sags as a parabola (4 · sag · t(1 − t)), and the ribbon is turned to face the camera and made half a
// pixel wider on each side than the wire; its alpha is how much of a pixel the wire covers there, so a 1 cm wire at 300 m is a
// faint even line, not a shimmering dotted one (0.7 px wide it still came out dotted; 28 Dec 2026). Where either end has no ground loaded the span collapses. Transparent, no shadows. Target 3.5.
Shader "Rally/Wire"
{
    Properties
    {
        _Fade ("Fade start, end (m)", Vector) = (210, 300, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/TerrainGround.hlsl"
            #include "../../Shaders/Foliage.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _Fade;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;   // end A: x, height over the ground, z
                float4 color : COLOR;
                float4 roots : TEXCOORD0;       // root A xz, root B xz (object)
                float4 span : TEXCOORD1;        // t, side (−1 / 1), sag (m), radius (m)
                float4 endB : TEXCOORD2;        // end B: x, height, z
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float4 color : TEXCOORD1;       // rgb, fade
                float3 across : TEXCOORD2;      // from the wire's middle, its radius, a pixel (m)
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 a = TransformObjectToWorld(float3(v.positionOS.x, 0, v.positionOS.z));
                float3 b = TransformObjectToWorld(float3(v.endB.x, 0, v.endB.z));
                float2 ra = TransformObjectToWorld(float3(v.roots.x, 0, v.roots.y)).xz, rb = TransformObjectToWorld(float3(v.roots.z, 0, v.roots.w)).xz;
                float fa, fb;
                a.y = GroundHeight(ra, fa) + v.positionOS.y;
                b.y = GroundHeight(rb, fb) + v.endB.y;
                float t = v.span.x, sag = v.span.z;
                float3 p = lerp(a, b, t);
                p.y -= 4 * sag * t * (1 - t);
                float3 tangent = b - a;
                tangent.y -= 4 * sag * (1 - 2 * t);
                float3 toCam = _WorldSpaceCameraPos - p;
                float dist = max(length(toCam), 0.01);
                float3 side = cross(tangent, toCam);
                side = side * rsqrt(max(dot(side, side), 1e-12));
                float pixel = dist * 2 / (abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y);   // metres a pixel covers at this distance
                float r = v.span.w;
                float w = r + pixel * 0.5;
                float fade = saturate((_Fade.y - distance(p.xz, _WorldSpaceCameraPos.xz)) / max(_Fade.y - _Fade.x, 1));
                float live = fa * fb;
                p += side * w * v.span.y * live;
                o.positionWS = p;
                o.positionCS = TransformWorldToHClip(p);
                o.color = float4(v.color.rgb, fade * live);
                o.across = float3(w * v.span.y, r, pixel);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                Light light = GetMainLight();
                float3 ambient = SampleSH(float3(0, 1, 0));
                // Seen from below, against the sky, a wire shows its shaded underside: dark, as real ones are by day (28 Dec 2026: it had the light of its top and was paler than the sky). Same width and coverage.
                float3 toWire = i.positionWS - _WorldSpaceCameraPos;
                half below = saturate(toWire.y * rsqrt(max(dot(toWire, toWire), 1e-4)) * 8);   // full from 7 degrees up
                float3 color = i.color.rgb * lerp(ambient + light.color * saturate(light.direction.y) * 0.6 + light.color * 0.15, ambient * 0.25, below);
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                color = RallyHeightFog(color, i.positionWS);
                float covered = min(saturate((i.across.y - abs(i.across.x)) / i.across.z + 0.5), 2 * i.across.y / i.across.z);
                return half4(color, i.color.a * covered);
            }
            ENDHLSL
        }
    }
}
