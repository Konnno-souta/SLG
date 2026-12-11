// ステータス上昇/低下の「縞模様の筒」。キャラを包む筒メッシュに貼る。
// UV.x = 周方向 (0→1), UV.y = 高さ (0=足元, 1=頭上)
// _Dir = +1 で縞が上へ流れる (上昇) / -1 で下へ流れる (低下)
// _Phase はスクリプト (StatStripeFX) が経過時間から毎フレーム入れる
Shader "StatStripeFX/Column"
{
    Properties
    {
        [HDR] _CoreColor ("Core (stripe leading edge)", Color) = (1,1,1,1)
        [HDR] _MainColor ("Main", Color) = (1.2,0.35,0.12,1)
        [HDR] _MainColor2 ("Main (top)", Color) = (1.3,0.8,0.25,1)
        _Dir ("Direction (+1 up / -1 down)", Float) = 1
        _Phase ("Phase (driven by script)", Float) = 0
        _Bands ("Bands", Float) = 4
        _Duty ("Stripe Width", Range(0.05,0.9)) = 0.42
        _Chevrons ("Chevrons around", Float) = 6
        _ChevronAmt ("Chevron Depth", Range(0,1)) = 0.35
        _Rim ("See-through front (0-1)", Range(0,1)) = 0.6
        _Fade ("Fade (driven by script)", Range(0,1)) = 1
        _Intensity ("Core HDR Intensity", Float) = 1.8
        _Additive ("Additive (0 Alpha - 1 Add)", Range(0,1)) = 0.35
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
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

            float4 _CoreColor, _MainColor, _MainColor2;
            float _Dir, _Phase, _Bands, _Duty, _Chevrons, _ChevronAmt, _Rim, _Fade, _Intensity, _Additive;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 wn : TEXCOORD1; float3 wp : TEXCOORD2; };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.wn = UnityObjectToWorldNormal(v.normal);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float aa(float th, float x)
            {
                float w = max(fwidth(x) * 0.75, 1e-4);
                return smoothstep(th - w, th + w, x);
            }

            float4 frag (v2f i) : SV_Target
            {
                float u = i.uv.x, v = i.uv.y;
                float dir = _Dir >= 0 ? 1.0 : -1.0;

                // 山形 (矢印のような) 縞: 周方向に折れ線でずらす。上昇なら上向き、低下なら下向きの山
                float chev = abs(frac(u * _Chevrons) - 0.5) * 2.0;           // 0..1..0
                float s = frac(v * _Bands - _Phase * dir + chev * _ChevronAmt * dir);
                // dir に合わせて「進む側」の端を芯にする
                float lead = dir > 0 ? s : 1.0 - s;
                float stripe = aa(1.0 - _Duty, lead);                           // 縞の本体
                float core = aa(1.0 - _Duty * 0.28, lead);                      // 進む側の白い芯

                // 高さ方向: 足元と頭上でフェード
                float vmask = smoothstep(0.0, 0.12, v) * (1.0 - smoothstep(0.72, 1.0, v));
                // 正面 (キャラに重なる所) は薄く、輪郭側は濃く
                float ndv = abs(dot(normalize(i.wn), normalize(_WorldSpaceCameraPos - i.wp)));
                float rim = lerp(1.0, 1.0 - ndv * 0.85, _Rim);

                float a = stripe * vmask * rim * _Fade;
                float3 col = lerp(_MainColor.rgb, _MainColor2.rgb, v);
                col = lerp(col, _CoreColor.rgb * _Intensity, core);
                return float4(col * a, a * (1.0 - _Additive));
            }
            ENDCG
        }
    }
}
