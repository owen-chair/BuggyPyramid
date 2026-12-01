Shader "Buggy Pyramid/Sliding sandstone"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Quarried sandstone", 2D) = "gray" {}
        _ClosedZ ("Closed centre Z in the baked room", Float) = -8.52
        _Travel ("Baked stroke in metres", Float) = 21.25
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _ClosedZ, _Travel;
            struct Input
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float2 dressing : TEXCOORD1;
                float2 positions01 : TEXCOORD2;
                float2 positions23 : TEXCOORD3;
                fixed4 pigment : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half tile : TEXCOORD1;
                half3 shade : COLOR0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Input v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                // Each stone carries five offline samples of the stationary torch field.
                // The sign identifies which pocket receives this wall.
                float phase = 4 * saturate((unity_ObjectToWorld._m23 - _ClosedZ) * sign(v.dressing.y) / max(_Travel, .01));
                half4 light = half4(v.positions01, v.positions23);
                half last = abs(v.dressing.y) - .02h;
                half value = light.x
                    + (light.y - light.x) * saturate(phase)
                    + (light.z - light.y) * saturate(phase - 1)
                    + (light.w - light.z) * saturate(phase - 2)
                    + (last - light.w) * saturate(phase - 3);
                o.shade = v.pigment.rgb * (1.0h / .68h)
                    * (half3(0.31299h,0.26200h,0.23812h) + value * half3(0.88005h,0.52720h,0.21821h));
                o.position = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.tile = v.dressing.x;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 origin = float2(frac(i.tile * .5), floor(i.tile * .5) * .5);
                float2 uv = origin + .00390625 + frac(i.uv) * .4921875;
                half3 color = saturate(i.shade * tex2Dgrad(_MainTex, uv, ddx(i.uv)*.4921875, ddy(i.uv)*.4921875).rgb * 1.79h);
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = GammaToLinearSpace(color);
                #endif
                return half4(color,1);
            }
            ENDCG
        }
    }
    Fallback Off
}