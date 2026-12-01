Shader "Buggy Pyramid/Khepri instruments"
{
    Properties
    {
        _MainTex ("Printed face and phosphor ink", 2D) = "white" {}
        _UdonKhepriLevels ("Tachometer, fuel and hull", Vector) = (0,1,1,0)
    }
    SubShader
    {
        Tags { "Queue"="Geometry+1" "RenderType"="Opaque" "DisableBatching"="False" }
        Pass
        {
            Cull Back ZWrite On
            CGPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            half4 _UdonKhepriLevels;
            struct Input
            {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
                float2 threshold : TEXCOORD1;
                fixed4 bar : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half brightness : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(Input v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = UnityObjectToClipPos(v.position);
                o.uv = v.uv;
                // Every vertex of a cell has the same channel and switch point.
                // Labels and solid glyphs bypass the level test.
                half lit = step(v.threshold.x, dot(v.bar.rgb, _UdonKhepriLevels.rgb));
                #ifdef UNITY_COLORSPACE_GAMMA
                    half off = .19h;
                #else
                    half off = .034h;
                #endif
                o.brightness = lerp(1.h, lerp(off, 1.h, lit), v.bar.a);
                return o;
            }
            fixed4 frag(Output i) : SV_Target
            {
                return fixed4(tex2D(_MainTex, i.uv).rgb * i.brightness, 1);
            }
            ENDCG
        }
    }
}
