// The ripe grain standing on a field (World/Farm/FarmLayer.Fields.cs): the shared grid's top, a crop's height over the drawn ground, and its walls round the
// field and along the front the combine works at; what is cut is clipped away (Field.hlsl), so the front moves with no mesh touched. Opaque, straws
// drawn as fine streaks with ragged ends, waves of wind over the top. Target 3.5.
Shader "Rally/Crop"
{
    Properties { }
    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
    #include "Field.hlsl"

    // position: x 0..1 along the row, y 0 ground .. 1 top, z 0..1 across the rows; part: 0 top, 1 the four outer walls, 2 the front (z: which side of the tool, 0 or 1)
    struct Attributes { float3 positionOS : POSITION; float2 part : TEXCOORD0; };
    struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float4 uv : TEXCOORD1; float3 k : TEXCOORD2; float3 normalWS : TEXCOORD3; };

    Varyings CropVert(Attributes a)
    {
        Varyings o;
        // The headland is cut when the work begins: the crop stands inside it.
        float2 inset = _FieldHead.xy * _FieldLook.z;
        float v = lerp(_FieldRows.x + inset.y, _FieldRows.x + 47 * _FieldRows.y - inset.y, a.positionOS.z), s = a.positionOS.x;
        float3 side = 0;
        if (a.part.x > 1.5)   // the front: the row's low side where it still stands, its high side where it is cut, the step between them at the tool
        {
            bool cut = (a.positionOS.z < 0.5) == (_FieldWork.z > 0);
            v = _FieldWork.x + (cut ? _FieldWork.y : 0);
        }
        float2 e = FieldEnds(v) + float2(inset.x, -inset.x);
        float u = lerp(e.x, e.y, s);
        if (a.part.x > 1.5) { float t = clamp(_FieldWork.w, e.x, e.y); u = a.positionOS.z < 0.5 ? lerp(e.x, t, s) : lerp(t, e.y, s); }
        float2 xz = FieldToWorld(float2(u, v));
        float found, f1;
        float h = GroundHeight(xz, found);
        float d = distance(xz, _WorldSpaceCameraPos.xz);
        float live = found * saturate((_FieldFade.y - d) / max(_FieldFade.y - _FieldFade.x, 1)) * (1 - RallySnowCover(h));
        float hx = GroundHeight(xz + float2(2, 0), f1), hz = GroundHeight(xz + float2(0, 2), f1);
        o.normalWS = normalize(float3(h - hx, 2, h - hz));
        o.positionWS = float3(xz.x, h + a.positionOS.y * _FieldHead.z * saturate(live * 3) - 0.05 * (1 - a.positionOS.y), xz.y);
        o.positionCS = TransformWorldToHClip(o.positionWS);
        if (a.part.x > 1.5 && _FieldWork.y <= 0) o.positionCS = float4(0, 0, 0, 0);   // nobody at work: no front
        o.uv = float4(u, v, e); o.k = float3(a.part.x, a.positionOS.y, live);
        return o;
    }

    // Clips what is cut and the ragged top of a wall.
    void CropClip(Varyings i)
    {
        float2 q = i.uv.xy;
        clip(i.k.z - 0.02);
        clip(min(q.x - i.uv.z, i.uv.w - q.x) + 0.02);
        if (i.k.x < 1.5)
        {
            // Rows done, and the strip at hand behind the tool.
            bool done = q.y < _FieldWork.x || q.y < _FieldWork.x + _FieldWork.y && (_FieldWork.w - q.x) * _FieldWork.z > 0;
            clip(done ? -1 : 1);
        }
        else clip(min(q.y - _FieldRows.x, _FieldRows.x + 47 * _FieldRows.y - q.y));
        if (i.k.x > 0.5) clip(1.0 - 0.22 * FieldHash(floor(float2((q.x + q.y * 0.7) * 22, _FieldRows.w))) - i.k.y);
    }

    half4 CropFrag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
    {
        CropClip(i);
        float2 q = i.uv.xy, xz = i.positionWS.xz + _VergeOrigin.xy;
        float n1 = FieldNoise(xz / 7.7), n2 = FieldNoise(xz / 0.35);
        float3 ripe = lerp(float3(0.385, 0.262, 0.068), float3(0.500, 0.355, 0.110), n1 * 0.6 + n2 * 0.4);
        float3 n = i.normalWS, albedo = ripe;
        if (i.k.x > 0.5)
        {
            float2 px = fwidth(q);
            float streak = FieldHash(floor(float2((q.x + q.y * 0.7) * 22, 7.1)));
            streak = lerp(streak, 0.5, saturate((px.x + px.y) * 12));
            albedo = ripe * lerp(0.55, 1.0, smoothstep(0.0, 0.9, i.k.y)) * (0.78 + 0.44 * streak);
            float3 g = normalize(cross(ddy(i.positionWS), ddx(i.positionWS)));   // the wall's own side, turned to the eye and half up: straws scatter the light
            if (dot(g, _WorldSpaceCameraPos - i.positionWS) < 0) g = -g;
            n = normalize(g + float3(0, 1.4, 0));
        }
        else
        {
            // Sprayer's wheel tracks, waves in the wind, the ears' fine grain.
            float2 wind = _RallyWind.xy * _Time.y * 1.6;
            float wave = FieldNoise((xz - wind) / 9.0) - 0.5;
            albedo *= 0.86 + 0.26 * n2 + 0.30 * wave * saturate(0.3 + _RallyWind.w);
            float foot = length(fwidth(xz)), ears = FieldNoise(xz / 0.085), rows = 0.5 + 0.5 * sin(q.y * 50.0 + n2 * 3.0);   // single ears, and the drilled rows, close by
            albedo *= lerp(1, lerp(0.62, 1.30, ears * 0.7 + rows * ears * 0.5), saturate(1.3 - foot * 14));
            float tram = min(abs(frac((q.y - _FieldHead.w) / 18.0) * 18.0 - 8.1), abs(frac((q.y - _FieldHead.w) / 18.0) * 18.0 - 9.9));
            albedo *= lerp(0.45, 1, smoothstep(0.1, 0.35, tram));
            n = normalize(n + float3(wave, 0, n2 - 0.5) * 0.35);
        }
        return half4(FieldLit(albedo, n, i.positionWS, i.positionCS, q), 1);
    }
    half4 CropDepth(Varyings i) : SV_Target { CropClip(i); return 0; }
    half4 CropNormals(Varyings i) : SV_Target { CropClip(i); return half4(normalize(i.normalWS), 0); }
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
            #pragma vertex CropVert
            #pragma fragment CropFrag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex CropVert
            #pragma fragment CropDepth
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex CropVert
            #pragma fragment CropNormals
            ENDHLSL
        }
    }
}
