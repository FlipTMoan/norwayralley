// Road tunnels and avalanche galleries (Roads/TunnelMesh): vertex-coloured concrete and sprayed rock. Vertex colour alpha
// says how far inside a tube a face is: 0 outside (portal faces, exposed tube, galleries: sun, shadows and sky light as
// usual), up to 0.9 deep inside, where the sun and the sky never reach and the tunnel's own lamps light it (_TunnelLight;
// faces 40 m and more from a portal), and 1 for the lamps themselves (emissive). Without this the inside beyond the 200 m
// shadow distance was lit by the sun. A faint world-space noise breaks up the shotcrete. WebGL 2 / WebGPU, target 3.5.
// _GroundClip (the tunnel tubes' material only; lights, signals and the gate share this shader without it): while the camera is
// outside every tube (_TunnelCamInside, TileWorld.UpdateTunnelHoles) nothing of a tube above the natural ground (UV0.x, from the
// DTM when TunnelMesh built it) is drawn, so a shallow tunnel or an underpass stays under the surface instead of standing on it
// like a building (owner 2026-12-06).
// _StreetLamp (the street lights' own material only, World/Lights/LightLayer): the lamp faces are the LED panels under the heads,
// lit like the world by day (dull grey-white) and warm white (4000 K, _StreetLampColor) at night, each mast switching on at its
// own point (UV0.y) of the global _StreetLampGlow run (World/Lights/LampSwitch). Tunnels, signals and the gate keep their lamps on.
Shader "Rally/Tunnel"
{
    Properties
    {
        _TunnelLight ("Lamp light inside", Color) = (1.0, 0.94, 0.82, 1)
        _LampGlow ("Lamp brightness", Range(1, 6)) = 3
        _GroundClip ("Hidden above the ground (camera outside)", Float) = 0
        _StreetLamp ("Street lamp heads (on at night only)", Float) = 0
        _StreetLampColor ("Street lamp LED (4000 K)", Color) = (1.0, 0.81, 0.65, 1)
    }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "../../Shaders/TerrainGround.hlsl"   // RallyEdgeShift: follows the ground's blend into the far terrain at the edge of the streamed world
    CBUFFER_START(UnityPerMaterial)
    float4 _TunnelLight;
    float _LampGlow;
    float _GroundClip;
    float _StreetLamp;
    float4 _StreetLampColor;
    CBUFFER_END
    float _TunnelCamInside;
    float _StreetLampGlow;
    // A tube fragment over the natural ground, seen from outside: not drawn.
    void ClipAboveGround(float3 positionWS, float groundY)
    {
        if (_GroundClip > 0.5 && _TunnelCamInside < 0.5 && positionWS.y > groundY) discard;
    }
    struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 color : COLOR; float2 uv : TEXCOORD0; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float4 color : TEXCOORD2; float groundY : TEXCOORD3; float lampAt : TEXCOORD4; };
    Varyings Vert(Attributes v)
    {
        Varyings o;
        o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
        o.positionWS.y += RallyEdgeShift(o.positionWS.xz);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        o.normalWS = TransformObjectToWorldNormal(v.normalOS);
        o.color = v.color;
        o.groundY = v.uv.x;
        o.lampAt = v.uv.y;
        return o;
    }
    float Hash12(float2 p) { float3 p3 = frac(p.xyx * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
    float VNoise(float2 p)
    {
        float2 c = floor(p), f = frac(p), u = f * f * (3 - 2 * f);
        return lerp(lerp(Hash12(c), Hash12(c + float2(1, 0)), u.x), lerp(Hash12(c + float2(0, 1)), Hash12(c + 1), u.x), u.y);
    }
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/AdditionalLights.hlsl"

            half4 Frag(Varyings i) : SV_Target
            {
                ClipAboveGround(i.positionWS, i.groundY);
                float3 n = normalize(i.normalWS);
                float inside = saturate(i.color.a / 0.9);
                if (i.color.a > 0.95)
                {
                    float3 glow = SRGBToLinear(i.color.rgb) * _LampGlow;
                    if (_StreetLamp > 0.5)
                    {
                        float on = saturate((_StreetLampGlow - i.lampAt) * 20.0);   // LampSwitch.Mast (Fade 0.05)
                        Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                        float3 panel = SRGBToLinear(i.color.rgb) * (sun.color * saturate(dot(n, sun.direction)) * sun.shadowAttenuation + SampleSH(n));
                        glow = lerp(panel, _StreetLampColor.rgb * _LampGlow, on);
                    }
                    return half4(MixFog(glow, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z)), 1);
                }
                float grain = VNoise(i.positionWS.xz * 1.7 + i.positionWS.y * 2.3) * 0.6 + VNoise(i.positionWS.zy * 6.1 + i.positionWS.x * 3.7) * 0.4;
                float3 albedo = SRGBToLinear(i.color.rgb) * (0.88 + 0.24 * grain);   // vertex colours are sRGB
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 outside = albedo * (light.color * saturate(dot(n, light.direction)) * light.shadowAttenuation + SampleSH(n));
                // Inside: the lamp light, a little stronger on the walls facing the road and on the floor strip.
                float3 lamp = albedo * _TunnelLight.rgb * (0.7 + 0.3 * saturate(n.y * 0.5 + 0.5));
                float3 color = lerp(outside, lamp, inside) + albedo * RallyAdditionalLights(i.positionWS, n, i.positionCS);   // headlights, inside too
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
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
            #pragma fragment ShadowFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            Varyings ShadowVert(Attributes v)
            {
                Varyings o = (Varyings)0;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionWS.y += RallyEdgeShift(o.positionWS.xz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.groundY = v.uv.x;
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(o.positionWS, o.normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            half4 ShadowFrag(Varyings i) : SV_Target { ClipAboveGround(i.positionWS, i.groundY); return 0; }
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
            half4 NullFrag(Varyings i) : SV_Target { ClipAboveGround(i.positionWS, i.groundY); return 0; }
            ENDHLSL
        }
    }
}
