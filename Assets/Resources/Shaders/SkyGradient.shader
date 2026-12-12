Shader "Arena/SkyGradient"
{
    Properties
    {
        _TopColor ("Top", Color) = (0.12, 0.32, 0.72, 1)
        _MidColor ("Mid", Color) = (0.35, 0.58, 0.88, 1)
        _HorizonColor ("Horizon", Color) = (0.82, 0.90, 0.97, 1)
        _GroundColor ("Ground", Color) = (0.55, 0.60, 0.58, 1)
        _SunColor ("Sun", Color) = (1.0, 0.92, 0.75, 1)
        _SunDir ("Sun Dir", Vector) = (-0.45, 0.62, 0.35, 0)
        _CloudTint ("Cloud Tint", Color) = (1.0, 1.0, 1.0, 1)
        _Exposure ("Exposure", Float) = 1.15
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _TopColor, _MidColor, _HorizonColor, _GroundColor, _SunColor, _CloudTint;
            float4 _SunDir;
            float _Exposure;
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }
            float hash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }
            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x),
                            lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y);
            }
            float fbm(float2 p)
            {
                float v = 0.0, a = 0.55;
                for (int k = 0; k < 5; k++)
                {
                    v += a * vnoise(p);
                    p = p * 2.13 + float2(17.3, 9.1);
                    a *= 0.52;
                }
                return v;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = d.y;
                // three-stop gradient, smooth (pow curves, no hard bands)
                float t1 = pow(saturate(1.0 - max(h, 0.0)), 2.6);
                float t2 = pow(saturate(1.0 - max(h, 0.0)), 7.0);
                float3 col = lerp(_TopColor.rgb, _MidColor.rgb, t1);
                col = lerp(col, _HorizonColor.rgb, t2);
                col = lerp(col, _GroundColor.rgb, saturate(-h * 6.0));
                // sun disc + wide glow + forward scattering haze
                float3 sd = normalize(_SunDir.xyz);
                float s = saturate(dot(d, sd));
                col += _SunColor.rgb * pow(s, 350.0) * 3.2;   // disc
                col += _SunColor.rgb * pow(s, 24.0) * 0.38;   // glow
                col += _SunColor.rgb * pow(s, 4.0) * 0.12;    // haze
                // procedural cumulus: fbm sampled with a STEREOGRAPHIC
                // projection (conformal: local shapes are preserved, so
                // clouds stay soft blobs). The previous projections both
                // stretched the noise — d.xz/(h+0.14) blew up near the
                // horizon into radial streaks, and plain d.xz compressed
                // one axis so features smeared into long diagonal streaks
                // (visible on both maps). The old thin cirrus sin-bands
                // are gone: they read as scratches across the sky.
                if (h > 0.015)
                {
                    float2 cp = d.xz / (1.0 + h) * 1.6 + float2(3.7, 1.3);
                    float f = fbm(cp);
                    float cov = smoothstep(0.50, 0.82, f);
                    float f2 = fbm(cp + normalize(sd.xz + 0.001) * 0.16);
                    float lit = saturate(0.55 + (f - f2) * 3.2);
                    float3 cloudCol = lerp(float3(0.52, 0.58, 0.68), float3(1.05, 1.03, 1.0), lit);
                    cloudCol *= _CloudTint.rgb;
                    cloudCol += _SunColor.rgb * pow(s, 6.0) * 0.18 * _CloudTint.r;
                    float fade = smoothstep(0.015, 0.16, h);
                    col = lerp(col, cloudCol, cov * fade * 0.92);
                }
                col *= _Exposure;
                // dither against banding
                col += (hash(i.pos.xy) - 0.5) / 255.0 * 1.6;
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
