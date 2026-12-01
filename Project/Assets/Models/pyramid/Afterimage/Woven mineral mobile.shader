Shader "Pyramid/Woven mineral mobile"
{
    Properties
    {
        [NoScaleOffset] _VaultStone ("Woven mineral pigments", 2D) = "white" {}
        [NoScaleOffset] _FlutterScore ("Recorded flutter", 2D) = "black" {}
        [NoScaleOffset] _Eddy ("Cobalt spiral", 2D) = "black" {}
        [NoScaleOffset] _WovenCrown ("Cross-section through the cloud", 2D) = "black" {}
        [HideInInspector] _Reach ("First station, last station, longest span", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Geometry+5" "RenderType"="Opaque" "DisableBatching"="True" }
        CGINCLUDE
            #include "UnityCG.cginc"
            #define WOVEN_MESH
            sampler2D _VaultStone, _FlutterScore, _Eddy, _WovenCrown;
            float4 _UdonAfterimageRide, _UdonAfterimageBeat, _Reach;
            #include "Cloud current.cginc"
            #include "Weave paths.cginc"
            #include "Weave coverage.cginc"
            struct Carrier
            {
                float4 vertex:POSITION;
                float4 corners:COLOR;
                float4 ring:TEXCOORD0;
                float4 shape:TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            #include "Woven surface.cginc"
        ENDCG
        Pass
        {
            Cull Front ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Weave
            #pragma fragment Trace
            #pragma multi_compile_local __ WOVEN_HANDOFF
            #pragma multi_compile_local __ WOVEN_WINDOW
            #pragma multi_compile_instancing
            ENDCG
        }
        Pass
        {
            Name "CLOUDDEPTH"
            Tags { "LightMode"="ShadowCaster" }
            Cull Front ZWrite On ColorMask 0
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex CloudOccluder
            #pragma fragment CloudDepth
            #pragma multi_compile_local __ WOVEN_HANDOFF
            #pragma multi_compile_local __ WOVEN_WINDOW
            #pragma multi_compile_instancing
            ENDCG
        }
    }
    Fallback Off
}
