// Depth-tested sign text: the font atlas is an ALPHA mask (its RGB is
// black), so plain Unlit/Transparent renders black glyphs. GUI/Text Shader
// colours the glyphs but uses ZTest Always, so labels showed through walls.
// This shader colours the glyphs from _Color * vertex colour, modulated by
// the atlas alpha, with a normal depth test (ZTest LEqual) so a sign is
// hidden by any geometry between it and the camera.
Shader "Custom/SignText"
{
    Properties
    {
        _MainTex ("Font Atlas", 2D) = "white" {}
        _Color ("Text Color", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" }
        Lighting Off
        ZWrite Off
        ZTest LEqual
        Cull Back
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            sampler2D _MainTex;
            fixed4 _Color;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed a = tex2D(_MainTex, i.uv).a;
                fixed4 col = _Color * i.color;
                col.a *= a;
                return col;
            }
            ENDCG
        }
    }
}
