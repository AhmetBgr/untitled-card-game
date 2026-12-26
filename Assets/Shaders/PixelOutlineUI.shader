// A one-pixel outline around a UI sprite, drawn outside its silhouette and nothing else. A second texture laid
// out on the same canvas can be merged into the silhouette, for art split into two layers (the soul well).
// Colour and fade come from the Image, so a Button's colour transition can show it on hover.
Shader "Custom/UI/PixelOutline"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        [NoScaleOffset] _SecondTex ("Second Layer", 2D) = "black" {}
        _Threshold ("Alpha Threshold", Range(0.01, 1)) = 0.3

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }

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
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct appdata { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; float2 local : TEXCOORD1; };

            sampler2D _MainTex, _SecondTex;
            float4 _MainTex_TexelSize, _ClipRect;
            fixed _Threshold;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.local = v.vertex.xy;
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }

            // 1 inside either layer.
            fixed Filled (float2 uv)
            {
                return step(_Threshold, max(tex2D(_MainTex, uv).a, tex2D(_SecondTex, uv).a));
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 px = _MainTex_TexelSize.xy;
                fixed around = max(max(Filled(i.uv + float2(px.x, 0)), Filled(i.uv - float2(px.x, 0))),
                                   max(Filled(i.uv + float2(0, px.y)), Filled(i.uv - float2(0, px.y))));
                fixed4 c = i.color;
                c.a *= around * (1 - Filled(i.uv));
                #ifdef UNITY_UI_CLIP_RECT
                c.a *= UnityGet2DClipping(i.local, _ClipRect);
                #endif
                return c;
            }
            ENDCG
        }
    }
}
