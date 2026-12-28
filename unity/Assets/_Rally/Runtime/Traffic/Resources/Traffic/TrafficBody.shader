// Traffic bodies and wheels (Traffic/VehicleMesh, tasks/plan_20261212_traffic.md §1.4): one body type per draw, instanced from CPU
// matrices (RenderMeshInstanced; WebGPU and WebGL 2 alike) with a per-instance paint and lamp state. Opaque, cull back.
// Vertex colour rgb is the part colour, a = 1 where the paint multiplies it. TEXCOORD0 = (lamp channel, 1 where the skin applies, skin uv).
// _Skin (VehicleSkin, painted in code, one per type): colour = paint × r + g, b gloss, a lamp lens (b 1 the lamp, 0 its indicator).
// Lamp channels (VehicleMesh.LampChannel): 1 head, 2 tail, 3 brake (tail + brake), 4 high brake lamp. _Lamps = (dipped beams and tail
// lamps: 2 the high beam, brake, left, right indicator), _HeadDip the dipped lamp's share of it (night: less, owner 2026-12-27); an indicator is left or right by its side of the car. _Paint.w = how dirty the car is (0..1).
// A parked car (ParkedCars) has _Lamps.x under 0: lamps off, and that much snow on what faces up.
// Lit like Rally/Boats: sun with shadows, ambient probe, street lamps, fog and height fog; on top of it a clear coat: the sky and the
// ground of the ambient probe mirrored by Fresnel over a horizon line, and the sun's glint. Road dirt from the sill up (_Dirt, from
// TrafficView: dust in summer, salt on a winter road). Ambient, dirt and both fogs are worked out per vertex (a smooth body barely differs
// from pixel to pixel). _Plain = 1 (phone budget, QUALITY without full traffic): the mirror per vertex too and no glint; that pixel costs
// what the flat shaded one before 2026-12-22 did (the texture read pays for the probe, the matrix and the fogs it no longer works out).
Shader "Rally/TrafficBody"
{
    Properties { [NoScaleOffset] _Skin ("Skin", 2D) = "white" {} _Dirt ("Dirt (rgb, amount)", Vector) = (0.13, 0.115, 0.09, 0.35) _Plain ("Plain", Float) = 0 _HeadDip ("Dipped head lamp", Float) = 1 }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "../../../World/Shaders/AdditionalLights.hlsl"
    #include "../../../World/Shaders/Foliage.hlsl"
    TEXTURE2D(_Skin); SAMPLER(sampler_Skin);
    CBUFFER_START(UnityPerMaterial)
        float4 _Dirt;
        float _Plain;
        float _HeadDip;
    CBUFFER_END
    struct Attributes
    {
        float3 positionOS : POSITION;
        float3 normalOS : NORMAL;
        float4 color : COLOR;
        float4 uv : TEXCOORD0;
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };
    UNITY_INSTANCING_BUFFER_START(TrafficProps)
        UNITY_DEFINE_INSTANCED_PROP(float4, _Paint)
        UNITY_DEFINE_INSTANCED_PROP(float4, _Lamps)
    UNITY_INSTANCING_BUFFER_END(TrafficProps)
    struct Varyings
    {
        float4 positionCS : SV_POSITION;
        float4 positionWS : TEXCOORD0;   // w the lamp: > 0 a head lamp, < 0 a red one
        float4 normalWS : TEXCOORD1;     // w dirt
        float4 color : TEXCOORD2;        // a: 1 the paint and its clear coat are on it, + 2 the skin applies
        float3 uv : TEXCOORD3;           // z the indicator; under 0 the snow on a parked car
        float4 ambient : TEXCOORD4;      // a: how bright the ground is to the sky; _Plain: the mirror's share on glass
        float4 mirrored : TEXCOORD5;     // the sky; _Plain: what this vertex mirrors, and its share on paint
        float4 fog : TEXCOORD6;          // colour × a + rgb
    };
    // What a clear coat (F0 0.045) and a window (which hides a dark cabin: more) mirror at a cosine to the eye.
    float2 Fresnel(float facing)
    {
        float g = 1 - saturate(facing), g4 = g * g * g * g;
        return float2(0.045 + 0.9 * g4 * g, 0.05 + 0.35 * g4);
    }
    // The world in the paint by the height of the mirrored ray: dark ground, a horizon, the sky.
    float3 Mirrored(float3 sky, float ground, float up) { return lerp(sky.ggg * ground, sky * (1.25 - 0.35 * saturate(up)), smoothstep(-0.12, 0.18, up)); }

    Varyings Vert(Attributes v)
    {
        Varyings o;
        UNITY_SETUP_INSTANCE_ID(v);
        float3 p = TransformObjectToWorld(v.positionOS), n = TransformObjectToWorldNormal(v.normalOS);
        o.positionCS = TransformWorldToHClip(p);
        float4 paint = UNITY_ACCESS_INSTANCED_PROP(TrafficProps, _Paint);
        float4 lamps = UNITY_ACCESS_INSTANCED_PROP(TrafficProps, _Lamps);
        float snowed = max(-lamps.x, 0);   // a parked car: no lamps, and the snow on it
        lamps.x = max(lamps.x, 0);
        bool coated = v.color.a > 0.5, skinned = v.uv.y > 0.5;
        o.color = float4(coated ? v.color.rgb * paint.rgb : v.color.rgb, (coated ? 1 : 0) + (skinned ? 2 : 0));
        float ch = v.uv.x, e = 0;
        float on = min(lamps.x, 1);
        if (ch > 0.5 && ch < 1.5)
        {
            // Dipped it throws its light down on the road: from in front a lamp, from beside a pale glass. High beam (2): straight in the eyes.
            float ahead = dot(TransformObjectToWorldDir(float3(0, 0, 1)), normalize(_WorldSpaceCameraPos - p));
            e = 2.5 * on * (lamps.x > 1.5 ? 1 : _HeadDip * lerp(0.12, 1, smoothstep(0.3, 0.95, ahead)));
        }
        else if (ch > 1.5 && ch < 2.5) e = -0.8 * on;
        else if (ch > 2.5 && ch < 3.5) e = -(0.8 * on + 2.2 * lamps.y);
        else if (ch > 3.5) e = -3.0 * lamps.y;
        // A lens is a few pixels of the skin: far away it is brighter instead of smaller, as a lamp in the night is seen (up to ×4 at 100 m).
        if (skinned) e *= 1 + min(distance(p, _WorldSpaceCameraPos) * 0.03, 3);
        o.positionWS = float4(p, e);
        o.uv = float3(v.uv.zw, ch > 0.5 && ch < 3.5 ? 2.5 * (v.positionOS.x < 0 ? lamps.z : lamps.w) : 0);
        if (snowed > 0 && (coated || skinned)) o.uv.z = -snowed * smoothstep(0.45, 0.85, normalize(v.normalOS).y);   // on roof, bonnet and boot; less on the screens, none in the wheel arches
        o.normalWS = float4(n, _Dirt.a * paint.w * smoothstep(1.05, 0.15, v.positionOS.y));
        float3 sky = SampleSH(float3(0, 1, 0));
        float ground = 0.7 * SampleSH(float3(0, -1, 0)).g / max(sky.g, 1e-4);
        o.ambient = float4(SampleSH(n) * (0.75 + 0.25 * n.y), ground);
        o.mirrored = float4(sky, 0);
        if (_Plain > 0.5)
        {
            float3 view = normalize(_WorldSpaceCameraPos - p);
            float2 f = Fresnel(dot(n, view));
            o.mirrored = float4(Mirrored(sky, ground, reflect(-view, n).y), f.x); o.ambient.a = f.y;
        }
        // Both fogs mix towards a colour: one factor and one term.
        float fog = ComputeFogFactor(o.positionCS.z);
        o.fog.rgb = RallyHeightFog(MixFog(float3(0, 0, 0), fog), p);
        o.fog.a = RallyHeightFog(MixFog(float3(1, 1, 1), fog), p).g - o.fog.g;
        return o;
    }
    half4 Frag(Varyings i) : SV_Target
    {
        float3 n = SafeNormalize(i.normalWS.xyz);   // (a normal of 0 is NaN, and the bloom makes a white sun of it)
        bool skinned = i.color.a > 1.5;
        float coat = skinned ? i.color.a - 2 : i.color.a;
        float4 skin = SAMPLE_TEXTURE2D(_Skin, sampler_Skin, i.uv.xy);
        float turn = 1 - skin.b;   // in a lens: the indicator's part
        if (!skinned) { skin = float4(1, 0, coat, i.positionWS.w != 0 ? 1 : 0); turn = 0; }
        float paint = skin.r * coat, lens = skin.a, gloss = skin.b * (1 - 0.8 * i.normalWS.w), glass = gloss * (1 - paint) * (1 - lens);
        float3 albedo = lerp(i.color.rgb * skin.r + skin.g, _Dirt.rgb, i.normalWS.w * (1 - lens));
        float snow = smoothstep(0.15, 0.45, -i.uv.z);
        albedo = lerp(albedo, float3(0.80, 0.82, 0.86), snow); gloss *= 1 - snow; glass *= 1 - snow; paint *= 1 - snow;
        Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS.xyz));
        float3 sun = light.color * light.shadowAttenuation;
        float3 beam = albedo * RallyAdditionalLights(i.positionWS.xyz, n, i.positionCS);
        beam /= 1 + 2.5 * max(beam.r, max(beam.g, beam.b));   // white paint in our headlights is bright, not a lamp of its own; dark paint, and a parked car far ahead, keep their light
        float3 color = albedo * (sun * saturate(dot(n, light.direction)) + i.ambient.rgb) + beam;
        UNITY_BRANCH if (_Plain > 0.5) color += i.mirrored.rgb * (gloss * i.mirrored.a + glass * i.ambient.a);
        else
        {
            float3 view = normalize(_WorldSpaceCameraPos - i.positionWS.xyz);
            float2 f2 = Fresnel(dot(n, view));
            float f = gloss * f2.x + glass * f2.y;
            color = color * (1 - f) + Mirrored(i.mirrored.rgb, i.ambient.a, reflect(-view, n).y) * f;
            float h = saturate(dot(n, SafeNormalize(light.direction + view))), h8 = h * h; h8 *= h8; h8 *= h8;
            float glint = h8 * h8; glint *= glint; glint *= glint; glint *= glint * glint;   // h^192
            color += sun * gloss * (glint * 1.6 + h8 * h8 * 0.04 * paint);
        }
        float3 lamp = (i.positionWS.w > 0 ? float3(1.0, 0.97, 0.88) : float3(-1.0, -0.05, -0.03)) * i.positionWS.w;
        color += lens * lerp(lamp, max(i.uv.z, 0) * float3(1.0, 0.45, 0.03), turn);
        return half4(color * i.fog.a + i.fog.rgb, 1);
    }
    float3 _LightDirection;
    Varyings ShadowVert(Attributes v)
    {
        Varyings o = (Varyings)0;
        UNITY_SETUP_INSTANCE_ID(v);
        o.positionCS = TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(v.positionOS), TransformObjectToWorldNormal(v.normalOS), _LightDirection));
        #if UNITY_REVERSED_Z
        o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
        #else
        o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
        #endif
        return o;
    }
    half4 NullFrag(Varyings i) : SV_Target { return 0; }
    half4 DepthNormalsFrag(Varyings i) : SV_Target { return half4(normalize(i.normalWS.xyz), 0); }
    ENDHLSL
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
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
            ZWrite On ZTest LEqual ColorMask 0 Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment NullFrag
            #pragma multi_compile_instancing
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment NullFrag
            #pragma multi_compile_instancing
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
