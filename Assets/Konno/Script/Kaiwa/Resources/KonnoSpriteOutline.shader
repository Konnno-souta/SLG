// 会話の立ち絵の「ふち（アウトライン）」を描く UI 用シェーダー。
// 立ち絵の形を少し太らせて、Image の色（イメージカラー）一色で塗る。
// 立ち絵本体はこの上に重ねて描くので、外側だけがふちとして見える。
//   ・_OutlineWidth … ふちの太さ（画面のピクセル）。ConversationPlayer が毎フレーム入れる
//   ・色と濃さ      … Image の Color（ConversationPlayer がキャラのイメージカラーを入れる）
// ライトは使わない（UI と同じ）。Mask / RectMask2D にも対応。
// Resources フォルダに置くので、ビルドにも自動で入る。
Shader "Konno/UI/SpriteOutline"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _OutlineWidth ("Outline Width (px)", Float) = 5

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15

        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
        CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float4 _MainTex_ST;
            float _OutlineWidth;

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                OUT.color = v.color * _Color;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                // 画面1ピクセル分の UV の動き（立ち絵の大きさが違っても、ふちの太さが同じになる）
                float2 dx = ddx(IN.texcoord) * _OutlineWidth;
                float2 dy = ddy(IN.texcoord) * _OutlineWidth;

                // まわり 16 方向（外側）と 8 方向（半分の距離）の一番濃い所を取る
                float a = tex2D(_MainTex, IN.texcoord).a;
                [unroll]
                for (int i = 0; i < 16; i++)
                {
                    float ang = i * 0.39269908; // 2π / 16
                    float2 o = cos(ang) * dx + sin(ang) * dy;
                    a = max(a, tex2Dgrad(_MainTex, IN.texcoord + o, float2(0, 0), float2(0, 0)).a);
                }
                [unroll]
                for (int j = 0; j < 8; j++)
                {
                    float ang = j * 0.78539816 + 0.39269908;
                    float2 o = (cos(ang) * dx + sin(ang) * dy) * 0.5;
                    a = max(a, tex2Dgrad(_MainTex, IN.texcoord + o, float2(0, 0), float2(0, 0)).a);
                }

                fixed4 color = fixed4(IN.color.rgb, IN.color.a * saturate(a * 1.5));

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                return color;
            }
        ENDCG
        }
    }
}
