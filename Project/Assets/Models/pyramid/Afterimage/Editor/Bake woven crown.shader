Shader "Hidden/Pyramid/Bake woven crown"
{
    SubShader
    {
        Pass
        {
            Cull Off ZTest Always ZWrite Off
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment Bake
            #include "UnityCG.cginc"
            sampler3D _Vapour;
            float4 Bake(v2f_img i):SV_Target
            {
                float v=saturate((128*i.uv.x-.5)/127);
                float sn,cs; sincos(6.2831853*i.uv.y,sn,cs);
                float3 cut=float3((v-.5)*1.58,.21+.46*sn,.35*cs+.12*(2*v-1));
                float2 crown=tex3Dlod(_Vapour,float4(.25+.25*cut.x,.25+.25*cut.y,.5+.5*cut.z,0)).rg;
                return float4(.24+.35*crown.r+.12*sn,crown.g,0,1);
            }
            ENDCG
        }
    }
    Fallback Off
}
