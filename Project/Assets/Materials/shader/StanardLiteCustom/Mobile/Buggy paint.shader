Shader "Buggy Pyramid/Buggy paint"
{
    Properties
    {
        _Color ("Paint tint", Color) = (1,1,1,1)
        [Gamma] _Metallic ("Metallic", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf BuggyPaint exclude_path:prepass exclude_path:deferred noforwardadd novertexlights noshadow nolightmap nodynlightmap nolppv noshadowmask nometa
        #include "VRChat.cginc"

        half4 _Color;
        half _Metallic;
        struct Input { fixed4 color : COLOR; };

        void surf(Input i, inout SurfaceOutput o)
        {
            o.Albedo = i.color.rgb * _Color.rgb;
            o.Alpha = 1;
        }

        inline half4 LightingBuggyPaint(SurfaceOutput s, UnityGI gi)
        {
            return half4(s.Albedo * OneMinusReflectivityFromMetallic(_Metallic) * gi.indirect.diffuse, 1);
        }

        inline void LightingBuggyPaint_GI(SurfaceOutput s, UnityGIInput data, inout UnityGI gi)
        {
            // The skinned bodies use the same directional probe response as the world's Standard Lite shader.
            half3 light = 0;
            #if defined(UNITY_SHOULD_SAMPLE_SH)
                light.r = shEvaluateDiffuseL1Geomerics(unity_SHAr.w, unity_SHAr.xyz, s.Normal);
                light.g = shEvaluateDiffuseL1Geomerics(unity_SHAg.w, unity_SHAg.xyz, s.Normal);
                light.b = shEvaluateDiffuseL1Geomerics(unity_SHAb.w, unity_SHAb.xyz, s.Normal);
            #endif
            gi.indirect.diffuse = (light == light) ? max(light, 0) : 0;
        }
        ENDCG
    }
    Fallback "VRChat/Mobile/Diffuse"
}
