Shader "Pyramid/Palm glint"
{
    SubShader
    {
        Tags { "Queue"="Transparent-4" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct Input { float4 p:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Pixel {float4 p:SV_POSITION; half2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO};
            Pixel vert(Input v)
            {
                Pixel o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_OUTPUT(Pixel,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 eye=UnityObjectToViewPos(float3(0,0,0));
                float size=length(mul((float3x3)unity_ObjectToWorld,float3(1,0,0)));
                eye.xy+=v.p.xy*.51*size;
                eye.z+=.029;
                o.p=mul(UNITY_MATRIX_P,float4(eye,1));o.uv=v.uv*2-1;return o;
            }
            half4 frag(Pixel i):SV_Target
            {
                half2 p=i.uv; half r=length(p);
                half diamond=abs(p.x)+abs(p.y);
                half hot=saturate(1-4.2h*diamond);
                half star=saturate(1-abs(p.x)*31-abs(p.y)*1.25)+saturate(1-abs(p.y)*32-abs(p.x)*1.62);
                half2 d=half2(.84*p.x+.54*p.y,-.54*p.x+.84*p.y);
                half spark=saturate(1-abs(d.y)*39)*saturate(1-abs(abs(d.x)-.53)*5.9);
                half shards=saturate(1-abs(d.x+.38*d.y)*41)*saturate(1-abs(abs(d.y)-.43)*7.4);
                return half4(half3(1,.53,.075)*(star+.38*saturate(1-2.3*r)+shards)+half3(.065,.56,1)*spark+half3(1,.92,.65)*hot,0);
            }
            ENDCG
        }
    }
}