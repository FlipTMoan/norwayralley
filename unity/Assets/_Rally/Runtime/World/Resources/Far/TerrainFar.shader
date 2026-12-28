// The far terrain past the streamed world (World/FarTerrain.cs, tasks/plan_20261211_far_horizon.md). Vertex: a clipmap ring
// displaced from the far heightmap (the bundle's 163.84 m far tiles in a toroidal RGHalf texture: height, glacier cover), minus the earth's curvature
// with refraction. Fragment: normal from the heightmap at its own spacing, colour from height, slope and latitude (forest
// below the tree line, the birch belt, heath, rock, glaciers, snow above the season's snow line and the season's snow, the sea), sun + sky,
// URP exp² fog from the view depth and the terrain's height fog. Pixels where the near clipmap draws (inside its square,
// where a tile is loaded) are discarded, so the near terrain always wins and its unloaded holes are filled. No shadows.
// Target 3.5 with texel fetches only (GLES 3.0 / WebGL 2 runs the same SubShader).
Shader "Rally/TerrainFar"
{
    Properties
    {
        _HeightFog ("Height fog: colour rgb, density a", Color) = (0.72, 0.78, 0.85, 0.0)
        _HeightFogBase ("Height fog base height", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+1" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "../../Shaders/TerrainGround.hlsl"

        // FAR_DIM, _FarHeights, _FarMap, _FarBounds, _FarLines and FarHeight: TerrainGround.hlsl (the near ground's edge blend reads them too).
        float4 _Level;          // (originX, originZ, cell, skirtDrop) per ring (Clipmap.Render)
        float4 _FarNear;        // world xz min / max of the near clipmap's square
        float _HeightFogBase;
        float4 _HeightFog;
        float _RallyHeightFogThin;   // the weather's thinning of the height fog, 0 (unset) … 1 (SkyAndTime, Core/AirLook.HeightFogThin)

        // Glacier cover 0..1 (OSM natural=glacier on the far grid: BundleSource.FarIce, bake_farice.py).
        float FarIce(float2 wxz)
        {
            float2 t = (wxz - _FarMap.xy) / _FarLines.w + _FarMap.zw;
            return max(SAMPLE_TEXTURE2D_LOD(_FarHeights, sampler_FarHeights, (t + 0.5) / FAR_DIM, 0).g, 0);
        }

        // Lake cover 0..1 (OSM natural=water: BundleSource.FarWater into the same channel as minus, bake_farwater.py).
        float FarWater(float2 wxz)
        {
            float2 t = (wxz - _FarMap.xy) / _FarLines.w + _FarMap.zw;
            return max(-SAMPLE_TEXTURE2D_LOD(_FarHeights, sampler_FarHeights, (t + 0.5) / FAR_DIM, 0).g, 0);
        }

        float FarInside(float2 wxz, float h) { return all(wxz >= _FarBounds.xy) && all(wxz <= _FarBounds.zw) && h > -1000 ? 1 : 0; }

        // The near clipmap draws here (FarTerrain gives way): inside its square where a coarse or fine tile is loaded.
        bool NearDraws(float2 wxz)
        {
            if (any(wxz <= _FarNear.xy) || any(wxz >= _FarNear.zw)) return false;
            float found = 0, mask;
            GroundHeightMask(wxz, found, mask);
            return found > 0.5;
        }

        struct Attributes { float3 positionOS : POSITION; float2 uv : TEXCOORD0; };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            float  found      : TEXCOORD1;
        };

        Varyings FarVert(Attributes v)
        {
            Varyings o;
            float2 wxz = _Level.xy + v.positionOS.xz * _Level.z;
            float h = FarHeight(wxz);
            o.found = FarInside(wxz, h);
            if (o.found < 0.5) h = 0;   // no long walls down to the no-data height
            float d = distance(wxz, _WorldSpaceCameraPos.xz);
            h -= _FarLines.z * d * d;           // the earth falls away (34 km: 79 m)
            h -= v.uv.x * _Level.w;             // skirt
            o.positionWS = float3(wxz.x, h, wxz.y);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            return o;
        }

        // Also nothing where the scene's exp² fog leaves under 2 % of the colour (fog weather, low cloud): the sky shows there as it
        // did before the far terrain, instead of a flat fog-coloured silhouette against a lighter sky.
        void FarClip(Varyings i)
        {
            clip(i.found - 0.5);
            float ff = unity_FogParams.x * max(-TransformWorldToView(i.positionWS).z - _ProjectionParams.y, 0);
            if (exp2(-ff * ff) < 0.02) discard;
            if (NearDraws(i.positionWS.xz)) discard;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FarVert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "../../Shaders/LeafSeason.hlsl"
            #include "../../Shaders/HeathMosaic.hlsl"

            float Hash12(float2 p) { float3 p3 = frac(p.xyx * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
            float VNoise(float2 p)
            {
                float2 c = floor(p), f = frac(p), u = f * f * (3 - 2 * f);
                return lerp(lerp(Hash12(c), Hash12(c + float2(1, 0)), u.x), lerp(Hash12(c + float2(0, 1)), Hash12(c + 1), u.x), u.y);
            }

            half4 Frag(Varyings i) : SV_Target
            {
                FarClip(i);
                float2 wxz = i.positionWS.xz;
                float s = _FarLines.w;
                // Height and normal from the heightmap at its own spacing (the vertices are 256–1024 m apart).
                float y = FarHeight(wxz);
                float hx0 = FarHeight(wxz - float2(s, 0)), hx1 = FarHeight(wxz + float2(s, 0));
                float hz0 = FarHeight(wxz - float2(0, s)), hz1 = FarHeight(wxz + float2(0, s));
                float3 n = normalize(float3(hx0 - hx1, 2 * s, hz0 - hz1));
                float slope = 1 - n.y;
                float n1 = VNoise(wxz / 900), n2 = VNoise(wxz / 230 + 7.3), n3 = VNoise(wxz / 2100 + 3.1);
                float heathShare = RallyHeathShare(wxz), tree = lerp(_FarLines.x, -150, heathShare);   // (World/HeathLine)

                // Below the tree line the forest canopy as the near terrain draws it past its trees (TerrainClipmap crownFar):
                // spruce / pine dark blue-green, the birch belt lighter towards the line; above it olive heath with pale lichen,
                // rock on steep faces and on the highest ground.
                float3 conifer = float3(0.034, 0.044, 0.019), birch = float3(0.060, 0.077, 0.026);   // Sentinel-2 brightness (2026-12-14), its bands turned into sRGB (2026-12-26, Editor/GroundTextures Gain)
                birch = lerp(birch, float3(0.20, 0.13, 0.02), _LeafSeason.z * RallyLeafColour(y, (n2 - 0.5) * 0.4));   // the birch belt turns with the trees
                float belt = smoothstep(tree - 300, tree - 30, y + (n1 - 0.5) * 160);
                float3 forest = lerp(conifer, birch, belt) * (0.8 + 0.4 * n2);
                float open = smoothstep(tree - 40, tree + 80, y + (n1 - 0.5) * 180);
                float3 heath = lerp(float3(0.090, 0.098, 0.056), float3(0.132, 0.138, 0.099), n2) * (0.9 + 0.2 * n3);
                heath = lerp(heath, dot(heath, float3(0.3, 0.59, 0.11)) * RALLY_HEATH_AUTUMN, RallyHeathAutumn(y));
                heath = lerp(heath, RallyHeathMosaic(wxz, y, 0) * (0.85 + 0.3 * n2), heathShare);
                float3 rock = float3(0.134, 0.130, 0.109) * (0.8 + 0.4 * n1);   // heath and rock: Sentinel-2 calibrated 2026-12-14 (were 0.15..0.22 / 0.19)
                float3 albedo = lerp(forest, heath, open);
                float rockW = saturate(saturate((slope - 0.22) * 4) + open * saturate((y - tree - 450 + (n3 - 0.5) * 300) / 500) * 0.7);
                albedo = lerp(albedo, rock, rockW);

                // Glaciers (white all year, blue-white ice where no fresh snow lies), then snow: the near terrain's rule above the
                // season's snow line (RallyLineSnow, TerrainClipmap w[7]) and the season's snow (SnowSeason.hlsl), patchy in
                // world-anchored noise, not on faces steeper than ~45°. Snowy forest stays dark (crowns over the snow).
                float ice = smoothstep(0.15, 0.6, FarIce(wxz) + (n2 - 0.5) * 0.2) * saturate((0.6 - slope) * 4);
                albedo = lerp(albedo, float3(0.72, 0.80, 0.87) * (0.94 + 0.12 * n2), ice);
                float snowRule = RallyLineSnow(y, 0.6 * n2 + 0.4 * n1, slope);
                float farWet;   // (2026-12-12) the near terrain's patch rule at its far limit: a smooth share by aspect, no blobs
                float seasonSnow = RallySnowPatch(RallySnowCover(y), wxz, n, 0.9, 1e5, farWet) * saturate((0.45 - slope) * 6);
                float snow = max(snowRule, seasonSnow);
                float3 snowColour = lerp(float3(0.80, 0.82, 0.86), float3(0.13, 0.16, 0.12) * (0.85 + 0.3 * n2), (1 - open) * (1 - ice) * 0.65);
                albedo = lerp(albedo, snowColour, snow);

                Light light = GetMainLight();
                float ndl = saturate(dot(n, light.direction));
                float3 color = albedo * (light.color * ndl + SampleSH(n));
                // The sea (0 m in the far tiles) past the 12 km sea plane: dark water mirroring the horizon.
                if (y < 0.5) color = lerp(float3(0.02, 0.035, 0.045), unity_FogColor.rgb, 0.55);
                // Lakes (bake_farwater.py; none until published): the same dark water, unless frozen and snowed over (winter snow).
                color = lerp(color, lerp(float3(0.02, 0.035, 0.045), unity_FogColor.rgb, 0.55), smoothstep(0.35, 0.65, FarWater(wxz)) * (1 - seasonSnow));

                // Fog from the view depth (not SV_Position.z, which is a window depth in the fragment).
                float dist = distance(i.positionWS, _WorldSpaceCameraPos);
                float viewZ = max(-TransformWorldToView(i.positionWS).z - _ProjectionParams.y, 0);
                color = MixFog(color, ComputeFogFactorZ0ToFar(viewZ));
                float heightFog = 1 - exp(-_HeightFog.a * (1 - saturate(_RallyHeightFogThin)) * dist * saturate(1 - (y - _HeightFogBase) / 250));
                color = lerp(color, unity_FogColor.rgb, saturate(heightFog));
                return half4(color, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FarVert
            #pragma fragment DepthFrag
            half4 DepthFrag(Varyings i) : SV_Target { FarClip(i); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex FarVert
            #pragma fragment DepthNormalsFrag
            half4 DepthNormalsFrag(Varyings i) : SV_Target
            {
                FarClip(i);
                float s = _FarLines.w;
                float2 wxz = i.positionWS.xz;
                float3 n = normalize(float3(FarHeight(wxz - float2(s, 0)) - FarHeight(wxz + float2(s, 0)), 2 * s, FarHeight(wxz - float2(0, s)) - FarHeight(wxz + float2(0, s))));
                return half4(n, 0);
            }
            ENDHLSL
        }
    }
}
