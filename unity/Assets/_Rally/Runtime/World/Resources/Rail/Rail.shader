// Rails and sleepers (Roads/RailMesh, part 1 of a tile's tracks), drawn over the road ribbon. The ribbon (Rally/Road) is drawn one step nearer than it is (Offset -1, -1), so that it hid rails 3 cm
// over it from some 30 m on, and they seemed to be made in front of the car (owner 2026-12-26). Here: Offset -2, -2, as the light pools. A rail is 7 to 11 cm wide, less than a pixel from 60 to 100 m
// on: it is kept about a pixel wide and gets fainter by as much instead (as Rally/Wire), so it neither ends nor flickers. UV0: the vertex's place across its rail (m, object xz); 0 for sleepers and
// the rails' sides, which fade out between _Near.x and _Near.y. Vertex colours as the house material takes them (linear). WebGL 2 / WebGPU, target 3.5.
Shader "Rally/Rail"
{
    Properties
    {
        _Near ("Sleepers fade from, to (m)", Vector) = (60, 110, 0, 0)
        _MinPixels ("Least width (px)", Float) = 1.2
        _Glint ("Glint toward the sun", Float) = 1.5
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-60" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            Offset -2, -2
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
            #include "../../Shaders/AdditionalLights.hlsl"
            #include "../../Shaders/Foliage.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _Near;
            float _MinPixels;
            float _Glint;
            CBUFFER_END
            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; float2 across : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float4 color : TEXCOORD2; float fog : TEXCOORD3; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS), a = TransformObjectToWorldDir(float3(v.across.x, 0, v.across.y), false), eye = p - _WorldSpaceCameraPos;
                float dist = max(length(eye), 0.01), wide = length(a), alpha;
                if (wide > 1e-4)
                {
                    // how many pixels wide a 9 cm rail is seen here: less the more one looks across it
                    float along = dot(eye, a) / (dist * wide), pixel = dist * 2 / (abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y);
                    float grow = clamp(_MinPixels * pixel / (0.09 * sqrt(max(1 - along * along, 1e-4))), 1, 12);
                    p += a * (grow - 1); alpha = 1 / grow;
                }
                else alpha = 1 - smoothstep(_Near.x, _Near.y, dist);
                o.positionWS = p; o.positionCS = TransformWorldToHClip(p); o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = float4(v.color.rgb, alpha); o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS); Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 color = i.color.rgb * (light.color * saturate(dot(n, light.direction)) * light.shadowAttenuation + SampleSH(n) + RallyAdditionalLights(i.positionWS, n, i.positionCS));
                // polished steel glints toward a low sun; the dark edge and the groove hardly
                float glint = saturate(dot(n, normalize(light.direction + normalize(_WorldSpaceCameraPos - i.positionWS)))); glint *= glint; glint *= glint; glint *= glint; glint *= glint; glint *= glint;
                color += light.color * light.shadowAttenuation * glint * glint * i.color.g * _Glint;
                return half4(RallyHeightFog(MixFog(color, i.fog), i.positionWS), i.color.a);
            }
            ENDHLSL
        }
    }
}
