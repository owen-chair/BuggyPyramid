Shader "Pyramid/Ferry reflection"
{
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float4 _UdonAfterimageRide,_UdonFerryFlow;
            struct Input {float4 p:POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_INPUT_INSTANCE_ID};
            struct Pixel {float4 p:SV_POSITION;float2 uv:TEXCOORD0;UNITY_VERTEX_OUTPUT_STEREO};
            Pixel vert(Input v){Pixel o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(Pixel,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.p=UnityObjectToClipPos(v.p);o.uv=v.uv*2-1;return o;}
            half4 frag(Pixel i):SV_Target
            {
                float2 p=i.uv;float t=_UdonAfterimageRide.x;
                float wave=.042*sin(p.y*21+t*3.7)+.021*sin(p.y*53-t*4.6);
                float side=abs(p.x+wave);float lane=abs(side-(.45-.26*p.y*p.y));
                float brush=saturate(.34+.52*sin(p.y*87+t*6+4.5*side)+.32*sin(p.y*39-t*4.4));
                float glint=exp2(-18*lane)*brush;
                float pool=saturate(1-dot(p,p))*(1-smoothstep(.58,1,abs(p.y)));
                return half4(pool*_UdonFerryFlow.z*(1-smoothstep(74.4,77.4,t))*(half3(.006,.045,.09)+glint*half3(.28,.16,.041)+brush*.06*half3(.09,.52,1)),0);
            }
            ENDCG
        }
    }
}