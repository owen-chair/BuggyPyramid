Shader "Buggy Pyramid/Painted limestone"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Mineral pigment", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            struct Attributes
            {
                float4 vertex : POSITION;
                half2 uv : TEXCOORD0;
                half4 light : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                half2 uv : TEXCOORD0;
                half3 light : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.light = v.light.rgb;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // Pigment and the torch bake use the same perceptual space as the adjoining masonry.
                half3 pigment = tex2D(_MainTex, i.uv).rgb;
                half3 color = saturate(i.light * pigment * half3(1.16h, 1.20h, 1.28h));
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = GammaToLinearSpace(color);
                #endif
                return half4(color, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
