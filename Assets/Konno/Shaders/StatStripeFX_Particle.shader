// ステータス上昇/低下用のパーティクル (トゥーン3段塗り)
// _Shape: 0=矢印 (上向き。下向きは startRotation で 180° 回す) 1=キラキラ 2=リング 3=光の玉 4=縦の光の線 (3D Start Size で細長く)
// 頂点カラーのα = 侵食量 (Color over Lifetime のαを下げると縁から削れて消える)
Shader "StatStripeFX/Particle"
{
    Properties
    {
        [HDR] _CoreColor ("Core", Color) = (1,1,1,1)
        [HDR] _MainColor ("Main", Color) = (1.2,0.35,0.12,1)
        _OutlineColor ("Outline", Color) = (0.45,0.05,0.02,1)
        [HDR] _GlowColor ("Glow (a = amount)", Color) = (1.4,0.4,0.1,0.6)
        _CoreTh ("Core Threshold", Range(0,1.5)) = 0.62
        _MainTh ("Main Threshold", Range(0,1)) = 0.28
        _OutlineTh ("Outline Threshold", Range(0,1)) = 0.1
        _Intensity ("Core HDR Intensity", Float) = 1.8
        _Additive ("Additive (0 Alpha - 1 Add)", Range(0,1)) = 0
        _Shape ("Shape 0Arrow 1Sparkle 2Ring 3Orb 4Streak", Range(0,4)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            float4 _CoreColor, _MainColor, _OutlineColor, _GlowColor;
            float _CoreTh, _MainTh, _OutlineTh, _Intensity, _Additive, _Shape;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            float aa(float th, float x)
            {
                float w = max(fwidth(x) * 0.75, 1e-4);
                return smoothstep(th - w, th + w, x);
            }

            // 太い山形の矢印 (上向き)。値が大きいほど内側
            float arrowShape(float2 p)
            {
                float2 q = float2(abs(p.x), p.y);
                // 山形: 先端 (0, 0.85) から左右下へ伸びる太い帯
                float d = (q.y + q.x * 1.15) - 0.55;          // 斜めの帯の中心線からの距離
                float band = 1.0 - abs(d) / 0.32;
                float inX = 1.0 - smoothstep(0.62, 0.9, q.x);
                float notBelow = smoothstep(-0.95, -0.7, p.y);
                return band * inX * notBelow;
            }

            float4 frag (v2f i) : SV_Target
            {
                float2 p = i.uv * 2.0 - 1.0;
                float2 ap = abs(p);
                float r = length(p);

                float sA = arrowShape(p);
                float sS = max(max(1.0 - (ap.x * 7.0 + ap.y), 1.0 - (ap.y * 7.0 + ap.x)), 1.0 - r * 3.2);
                float sR = 1.0 - abs(r - 0.78) / 0.12;
                float sO = 1.0 - r;
                float sL = (1.0 - ap.x) * (1.0 - ap.y * ap.y);                     // 縦の光の線: 中央が芯、上下の端で細る
                float s = _Shape < 0.5 ? sA : (_Shape < 1.5 ? sS : (_Shape < 2.5 ? sR : (_Shape < 3.5 ? sO : sL)));
                s -= (1.0 - i.color.a);

                float o = aa(_OutlineTh, s);
                float m = aa(_MainTh, s);
                float c = aa(_CoreTh, s);
                float3 col = lerp(_OutlineColor.rgb, _MainColor.rgb * i.color.rgb, m);
                col = lerp(col, _CoreColor.rgb * _Intensity, c);
                float a = o * lerp(_OutlineColor.a, _MainColor.a, m);
                float g = smoothstep(0.0, max(_OutlineTh, 1e-3), s) * _GlowColor.a * (1.0 - a);
                return float4(col * a + _GlowColor.rgb * g, a * (1.0 - _Additive));
            }
            ENDCG
        }
    }
}
