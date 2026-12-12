Shader "Hidden/ArenaPostFX"
{
    Properties { _MainTex ("Texture", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass // 0 bright pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float _Threshold;
            fixed4 frag(v2f_img i) : SV_Target
            {
                fixed4 c = tex2D(_MainTex, i.uv);
                float lum = dot(c.rgb, float3(0.2126, 0.7152, 0.0722));
                float k = smoothstep(_Threshold, _Threshold + 0.55, lum);
                return fixed4(c.rgb * k, 1);
            }
            ENDCG
        }
        Pass // 1 blur (9-tap gaussian-ish)
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_TexelSize; float2 _Dir;
            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 o = _Dir * _MainTex_TexelSize.xy;
                fixed3 c = tex2D(_MainTex, i.uv).rgb * 0.227;
                c += (tex2D(_MainTex, i.uv + o).rgb + tex2D(_MainTex, i.uv - o).rgb) * 0.194;
                c += (tex2D(_MainTex, i.uv + o * 2).rgb + tex2D(_MainTex, i.uv - o * 2).rgb) * 0.121;
                c += (tex2D(_MainTex, i.uv + o * 3).rgb + tex2D(_MainTex, i.uv - o * 3).rgb) * 0.054;
                c += (tex2D(_MainTex, i.uv + o * 4).rgb + tex2D(_MainTex, i.uv - o * 4).rgb) * 0.016;
                return fixed4(c, 1);
            }
            ENDCG
        }
        Pass // 2 composite: bloom + grade + vignette + sharpen-ish contrast
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; sampler2D _BloomTex; sampler2D _AOTex;
            float _Bloom; float _Saturation; float _Contrast; float _Exposure; float _Vignette; float _Sharpen;
            float4 _MainTex_TexelSize;
            fixed4 frag(v2f_img i) : SV_Target
            {
                fixed3 c = tex2D(_MainTex, i.uv).rgb;
                // unsharp mask (crisp detail at high render scale)
                float2 tx = _MainTex_TexelSize.xy;
                fixed3 blur = (tex2D(_MainTex, i.uv + float2(tx.x, 0)).rgb +
                               tex2D(_MainTex, i.uv - float2(tx.x, 0)).rgb +
                               tex2D(_MainTex, i.uv + float2(0, tx.y)).rgb +
                               tex2D(_MainTex, i.uv - float2(0, tx.y)).rgb) * 0.25;
                c += (c - blur) * _Sharpen;
                c *= tex2D(_AOTex, i.uv).r;
                c += tex2D(_BloomTex, i.uv).rgb * _Bloom;
                c *= _Exposure;
                // ACES filmic tonemap (Narkowicz approximation)
                c = saturate((c * (2.51 * c + 0.03)) / (c * (2.43 * c + 0.59) + 0.14));
                float lum = dot(c, float3(0.2126, 0.7152, 0.0722));
                c = lerp(float3(lum, lum, lum), c, _Saturation);
                c = (c - 0.5) * _Contrast + 0.5;
                float2 d = i.uv - 0.5;
                c *= 1.0 - dot(d, d) * _Vignette;
                return fixed4(saturate(c), 1);
            }
            ENDCG
        }

        Pass // 3 FXAA (quality AA; render-scale supersampling does the heavy lifting)
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_TexelSize;
            float lum(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }
            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 tx = _MainTex_TexelSize.xy;
                float3 c = tex2D(_MainTex, i.uv).rgb;
                float lC = lum(c);
                float lN = lum(tex2D(_MainTex, i.uv + float2(0, tx.y)).rgb);
                float lS = lum(tex2D(_MainTex, i.uv - float2(0, tx.y)).rgb);
                float lE = lum(tex2D(_MainTex, i.uv + float2(tx.x, 0)).rgb);
                float lW = lum(tex2D(_MainTex, i.uv - float2(tx.x, 0)).rgb);
                float lMin = min(lC, min(min(lN, lS), min(lE, lW)));
                float lMax = max(lC, max(max(lN, lS), max(lE, lW)));
                if (lMax - lMin < 0.06) return fixed4(c, 1);
                float2 dir = float2(-(lN - lS), lE - lW);
                float dirLen = max(abs(dir.x), abs(dir.y));
                dir = clamp(dir / max(dirLen, 1e-5), -2.0, 2.0) * tx;
                float3 a = 0.5 * (tex2D(_MainTex, i.uv + dir * (1.0/3.0 - 0.5)).rgb +
                                  tex2D(_MainTex, i.uv + dir * (2.0/3.0 - 0.5)).rgb);
                float3 b = a * 0.5 + 0.25 * (tex2D(_MainTex, i.uv + dir * -0.5).rgb +
                                             tex2D(_MainTex, i.uv + dir * 0.5).rgb);
                float lB = lum(b);
                return fixed4((lB < lMin || lB > lMax) ? a : b, 1);
            }
            ENDCG
        }

        Pass // 4 SSAO: depth-difference contact occlusion
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _CameraDepthTexture; float4 _MainTex_TexelSize; float _AOStrength;
            float lin(float2 uv) { return Linear01Depth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv)); }
            fixed4 frag(v2f_img i) : SV_Target
            {
                float d = lin(i.uv);
                if (d > 0.999) return fixed4(1,1,1,1);
                float2 tx = _MainTex_TexelSize.xy * 2.0;
                float occ = 0.0; float wsum = 0.0;
                // 12 taps, two radii; neighbour closer than centre occludes
                for (int k = 0; k < 12; k++)
                {
                    float a = k * 0.5236;
                    float rad = (k % 2 == 0) ? 5.0 : 13.0;
                    float2 off = float2(cos(a), sin(a)) * tx * rad;
                    float dn = lin(i.uv + off);
                    float diff = (d - dn) * _ProjectionParams.z; // metres closer
                    float w = 1.0 / (1.0 + rad * 0.18);
                    occ += saturate(diff * 2.2) * saturate(1.0 - diff * 0.16) * w;
                    wsum += w;
                }
                float ao = 1.0 - saturate(occ / wsum * 3.4) * _AOStrength * 0.62;
                return fixed4(ao, ao, ao, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
