// The Last Delivery - PS2 ekran efekti.
// Düşük çözünürlüklü oyun görüntüsünü ekrana basarken renkleri azaltır, 4x4 Bayer dithering,
// hafif tarama çizgisi, film greni ve vinyet ekler. PS2Display bileşeni bu shader'ı kullanır.
Shader "TheLastDelivery/PS2Screen"
{
    Properties
    {
        [PerRendererData] _MainTex ("Texture", 2D) = "white" {}
        _ColorLevels ("Color Levels", Range(2, 256)) = 32
        _DitherStrength ("Dither Strength", Range(0, 1)) = 0.6
        _Vignette ("Vignette", Range(0, 1)) = 0.35
        _Grain ("Grain", Range(0, 0.2)) = 0.03
        _Scanlines ("Scanlines", Range(0, 0.5)) = 0.06
        _Peephole ("Peephole", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Opaque" "IgnoreProjector"="True" "PreviewType"="Plane" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _MainTex_TexelSize;
            float _ColorLevels;
            float _DitherStrength;
            float _Vignette;
            float _Grain;
            float _Scanlines;
            float _Peephole;

            static const float BAYER[16] =
            {
                 0.0,  8.0,  2.0, 10.0,
                12.0,  4.0, 14.0,  6.0,
                 3.0, 11.0,  1.0,  9.0,
                15.0,  7.0, 13.0,  5.0
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            float hash12(float2 p)
            {
                return frac(sin(dot(p, float2(12.9898, 78.233))) * 43758.5453);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // Kapı deliği: balık gözü mercek (ortası büyür) ve yuvarlak siyah çerçeve.
                float aspect = _MainTex_TexelSize.z / max(_MainTex_TexelSize.w, 1.0);
                float2 pc = i.uv - 0.5;
                pc.x *= aspect;
                float pr = length(pc);
                float2 lens = pc * (0.72 + 0.75 * pr * pr);
                lens.x /= aspect;
                float2 uv = lerp(i.uv, lens + 0.5, _Peephole);

                float3 col = tex2D(_MainTex, uv).rgb;

                // Renk azaltmayı göze daha doğal gelen gama uzayında yap.
                #ifndef UNITY_COLORSPACE_GAMMA
                col = LinearToGammaSpace(col);
                #endif

                // Düşük çözünürlüklü görüntüdeki piksel koordinatı.
                float2 pix = floor(i.uv * _MainTex_TexelSize.zw);

                // 4x4 Bayer dithering + renk kademesi azaltma.
                int index = (int)(fmod(pix.y, 4.0) * 4.0 + fmod(pix.x, 4.0));
                float threshold = (BAYER[index] + 0.5) / 16.0 - 0.5;
                float steps = max(_ColorLevels - 1.0, 1.0);
                col = floor(col * steps + 0.5 + threshold * _DitherStrength) / steps;

                // Hafif tarama çizgisi.
                col *= 1.0 - _Scanlines * fmod(pix.y, 2.0);

                // Film greni.
                col += (hash12(pix + frac(_Time.y) * 113.0) - 0.5) * _Grain;

                // Vinyet.
                float2 c = i.uv - 0.5;
                col *= saturate(1.0 - dot(c, c) * _Vignette * 2.5);
                // Kapı deliği çerçevesi: daire dışı siyah, içi kenara doğru kararır.
                float ring = smoothstep(0.475, 0.455, pr) * saturate(1.0 - pr * pr * 2.2);
                col *= lerp(1.0, ring, _Peephole);

                col = saturate(col);

                #ifndef UNITY_COLORSPACE_GAMMA
                col = GammaToLinearSpace(col);
                #endif

                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
}
