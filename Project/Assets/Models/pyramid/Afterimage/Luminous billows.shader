Shader "Pyramid/Luminous billows"
{
    Properties
    {
        [NoScaleOffset] _Density ("Bank and scroll density, light transport and winding", 3D) = "" {}
        [NoScaleOffset] _Relief ("Small billow crowns and slope", 3D) = "" {}
        _CurrentLight ("Travelling inner light", Range(0,1)) = 1
        [NoScaleOffset] _CastLight ("Light reaching each billow from its neighbours", 2D) = "white" {}
        [NoScaleOffset] _Poses ("Song-sampled cloud frames", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent-50" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual
            Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma vertex Slice
            #pragma fragment Scatter
            #include "UnityCG.cginc"
            #include "Billow material.cginc"
            sampler3D _Density, _Relief;
            sampler2D _Poses, _CastLight;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            half _CurrentLight;
            float4 _Poses_TexelSize, _UdonAfterimageRide, _UdonAfterimageBeat;

            struct Carrier
            {
                float4 vertex:POSITION; // corner signs, eye-space slice depth
                float4 cell:TEXCOORD0;  // first pose row, family, seed, spiral flag
                float4 slab:TEXCOORD1;  // thickness, strand palette, mobile slab depth and thickness
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Volume
            {
                float4 pos:SV_POSITION;
                float4 samplePos:TEXCOORD0;
                half4 lighting:TEXCOORD1;
                float4 flow:TEXCOORD2;
                float4 rayStep:TEXCOORD3;
                float4 screen:TEXCOORD4; // projected sample plane before biasing the raster depth
                half4 key:TEXCOORD5;   // light in material space, forward scattering
                half4 cast:TEXCOORD6;  // neighbour transmission at four tetrahedral probes
                float2 water:TEXCOORD7; // ride-frame height and height change per unit eye depth
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Volume Slice(Carrier v)
            {
                Volume o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Volume,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=float4(2,2,2,1);
                float t=_UdonAfterimageRide.x;
                if(t<foldWord || t>=cloudEnd)return o;
                #if defined(SHADER_API_MOBILE)
                    // Integrate the same ellipsoids in fewer, thicker slabs on a tile GPU.
                    if(v.slab.z<0)return o;
                    v.vertex.z=v.slab.z;
                    v.slab.x=v.slab.w;
                #endif
                float u=saturate((t-foldWord)/(cloudEnd-foldWord));
                float2 uv=float2(lerp(.5*_Poses_TexelSize.x,1-.5*_Poses_TexelSize.x,u),v.cell.x);
                float4 centre=tex2Dlod(_Poses,float4(uv,0,0));
                if(centre.w<.001)return o;
                centre.xz+=float2(-940,240);
                float depth=-UnityObjectToViewPos(centre.xyz).z;
                float dz=v.vertex.z-depth;
                if(abs(dz)>37+.5*v.slab.x)return o;
                float4 X=tex2Dlod(_Poses,float4(uv+float2(0,_Poses_TexelSize.y),0,0));
                float4 Y=tex2Dlod(_Poses,float4(uv+float2(0,2*_Poses_TexelSize.y),0,0));
                float4 Z=tex2Dlod(_Poses,float4(uv+float2(0,3*_Poses_TexelSize.y),0,0));
                // Intersect the ellipsoid in material space with this eye's view plane.
                // Every stamp uses the same ordered stack, including when looking backwards.
                float3 facing=-UNITY_MATRIX_MV[2].xyz;
                float3 n=float3(dot(facing,X.xyz),dot(facing,Y.xyz),dot(facing,Z.xyz));
                float inv=rsqrt(max(1e-6,dot(n,n)));
                float h=dz*inv;
                float halfStep=.5*v.slab.x;
                float closest=max(0,abs(h)-halfStep*inv);
                if(closest>=1)return o;
                n*=inv;
                float3 U=normalize(cross(n,abs(n.y)>.84?float3(1,0,0):float3(0,1,0)));
                float3 V=cross(n,U);
                float3 localEye=mul(unity_WorldToObject,float4(_WorldSpaceCameraPos,1)).xyz-centre.xyz;
                float3 yz=cross(Y.xyz,Z.xyz);
                float determinant=dot(X.xyz,yz);
                float3 eyeQ=float3(dot(localEye,yz),dot(localEye,cross(Z.xyz,X.xyz)),dot(localEye,cross(X.xyz,Y.xyz)))/determinant;
                // Project the whole depth interval onto its sampling plane.
                // The ellipse both expands and shifts sideways in an oblique eye.
                float zNear=max(_ProjectionParams.y,max(v.vertex.z-halfStep,depth-rcp(inv)));
                float zFar=max(zNear,min(v.vertex.z+halfStep,depth+rcp(inv)));
                float2 scale=v.vertex.z/float2(zNear,zFar);
                float2 eyeUV=float2(dot(eyeQ,U),dot(eyeQ,V));
                float2 extent=scale.x*sqrt(saturate(1-closest*closest))+.5*(scale.x-scale.y)*abs(eyeUV);
                float2 corner=(1-.5*(scale.x+scale.y))*eyeUV+v.vertex.xy*extent;
                float3 q=n*h+corner.x*U+corner.y*V;
                float3 pos=centre.xyz+X.xyz*q.x+Y.xyz*q.y+Z.xyz*q.z;
                o.pos=UnityObjectToClipPos(float4(pos,1));
                o.samplePos=float4(q,v.cell.w);
                o.lighting=half4(v.cell.y,X.w,centre.w,Z.w);
                // The ray slopes interpolate linearly across an eye-depth plane.
                // Take their length per pixel, including for an off-axis VR eye.
                float3 viewPos=UnityObjectToViewPos(pos);
                o.flow=float4(Y.w,v.cell.z,viewPos.xy / -viewPos.z);
                o.rayStep=float4((q-eyeQ)/v.vertex.z,halfStep);
                o.water=float2(pos.y-waterLevel,(pos.y-centre.y-localEye.y)/v.vertex.z);
                o.screen=ComputeScreenPos(o.pos);
                // Rasterize at the front of the interval. A surface cutting the
                // near half must still allow that half to scatter light.
                float front=max(_ProjectionParams.y,v.vertex.z-halfStep);
                float4 frontClip=mul(UNITY_MATRIX_P,float4(viewPos*(front/v.vertex.z),1));
                o.pos.z=frontClip.z/frontClip.w*o.pos.w;
                float3 light=billowKey;
                float3 lightQ=float3(dot(light,yz),dot(light,cross(Z.xyz,X.xyz)),dot(light,cross(X.xyz,Y.xyz)))/determinant;
                float3 metric=v.cell.w>.25 ? float3(1,1,.81) : float3(1.05,.83,1.55);
                o.key=half4(normalize(lightQ*metric),saturate(dot(normalize(pos-centre.xyz-localEye),light)));
                o.cast=tex2Dlod(_CastLight,float4(uv.x,uv.y+1.5*_Poses_TexelSize.y,0,0));
                return o;
            }
            half4 SampleBillow(Volume i,float3 q,float stepLength)
            {
                float t=_UdonAfterimageRide.x;
                float variant=i.samplePos.w, seed=i.flow.y;
                float3 light=i.key.xyz;
                float3 objectQ=q;
                float2 turn;
                float3 uv=BillowUVW(q,variant,seed,t,turn);
                light.xy=float2(turn.x*light.x-turn.y*light.y,turn.y*light.x+turn.x*light.y);
                if(variant<=.25)light.xz*=float2(seed>.53?-1:1,seed>.29?1:-1);
                half4 gas=tex3D(_Density,uv);
                UNITY_BRANCH if(gas.r<.002h)return 0;
                half4 transport=tex3D(_Density,uv+float3(0,.5,0));
                half3 escape=2*transport.rgb-1;
                UNITY_BRANCH if(i.screen.w<84 && variant<.25)
                {
                    // Continuous coordinates across the tile. The main atlas
                    // owns the outline; minor caps have relief in the lit body
                    // and cut right through shallow material at selected rims.
                    float3 tile=float3(uv.x*4-1,uv.y*4-1,uv.z*2-1)*float3(2.20,1.74,3.25)+seed*5;
                    half4 relief=tex3Dlod(_Relief,float4(tile,saturate((i.screen.w-26)/50)));
                    half influence=(1-smoothstep(54,84,i.screen.w))*(.33h+.67h*gas.g);
                    half carve=influence*(relief.a-.54h)*.69h;
                    gas.r=saturate(gas.r+min(0,carve)+max(0,carve)*smoothstep(.002h,.28h,gas.r));
                    escape+=(2*relief.rgb-1)*influence*(.25h+.24h*(1-gas.r));
                }
                half direct=saturate(gas.g+1.28h*dot(escape,light));
                float4 weights=.25+float4(dot(objectQ,float3(1,1,1)),dot(objectQ,float3(1,-1,-1)),
                                          dot(objectQ,float3(-1,1,-1)),dot(objectQ,float3(-1,-1,1)))*.5;
                half incident=saturate(dot(weights,i.cast));
                direct=smoothstep(.08h,.96h,direct)*lerp(.18h,1.h,incident);
                // The cobalt scroll travels through the clearer bank. Its
                // pigment follows it all the way into the right-hand river.
                half family=variant>.85 ? .10h : i.lighting.x;
                // These are linear-light radiances. Density, sky visibility
                // and transfer coefficients are linear data at import.
                half3 shade=lerp(half3(.0016,.0035,.025),half3(.002,.010,.026),family);
                half3 sky=lerp(half3(.018,.052,.255),half3(.019,.108,.254),family);
                half3 sun=lerp(half3(.047,.122,.49),half3(.065,.300,.53),family);
                half3 radiance=shade+sky*(.037h+.59h*gas.g*gas.g)*(.68h+.32h*incident);
                radiance+=sun*direct*(.57h+.49h*direct);
                half silver=transport.a*direct*direct*(.18h+.59h*i.key.w)
                            +.22h*direct*direct*smoothstep(.46h,.86h,dot(escape,light));
                radiance+=silver*lerp(half3(.17,.31,.52),half3(.27,.47,.57),family);
                float phase=i.flow.x+7.1*gas.a+.8*q.z;
                float wave=CurrentSignal(phase,t);
                wave=variant>.25 ? ScrollLight(gas.a,t) : wave*wave*wave*wave;
                if(variant>.85)wave=.26+.74*wave;
                half energy=_CurrentLight*gas.b*wave*i.lighting.y*(.79h+.27h*_UdonAfterimageBeat.z);
                half3 electric=lerp(half3(.020,.255,1.42),half3(.043,.72,1.18),family);
                if(variant>.85)
                {
                    electric=half3(.020,.29,1.52);
                    radiance+=_CurrentLight*half3(.004,.062,.38)*(.29h+.71h*wave)*(1-.62h*gas.g);
                }
                radiance+=electric*energy*(.48h+1.20h*transport.a+.25h*gas.g);
                half3 mineral=lerp(half3(.009,.13,.14),half3(.17,.012,.084),family);
                radiance+=mineral*(1-smoothstep(.13,.87,i.lighting.w))*(.34+.51*direct);
                float extinction=gas.r*i.lighting.z*(variant>.25?1.22:lerp(1.18,.79,family));
                half alpha=1-exp2(-1.442695*extinction*stepLength);
                #ifdef UNITY_COLORSPACE_GAMMA
                    radiance=LinearToGammaSpace(max(radiance,0));
                #endif
                return half4(radiance*alpha,alpha);
            }
            struct ScatterResult {half4 colour:SV_Target;float depth:SV_Depth;};
            ScatterResult Scatter(Volume i)
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // Intersect this pixel's ray with the whole slab, including a thin
                // fold that passes between slice centres. The sorted premultiplied
                // samples depth-test against the opaque scene in both eyes.
                float3 q=i.samplePos.xyz, ray=i.rayStep.xyz;
                float a=max(dot(ray,ray),1e-9), b=dot(q,ray);
                float disc=b*b-a*(dot(q,q)-1);
                clip(disc);
                float root=sqrt(max(0,disc));
                float near=max(-i.rayStep.w,(-b-root)/a);
                float far=min(i.rayStep.w,(-b+root)/a);
                float plane=i.screen.w;
                near=max(near,_ProjectionParams.y-plane);
                float scene=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture,i.screen.xy/plane));
                // A camera without a depth texture can bind the near clear
                // value. Its hardware depth test still uses the integrated hit.
                if(scene>_ProjectionParams.y*1.001)far=min(far,scene-plane);
                clip(far-near);
                #if defined(SHADER_API_MOBILE)
                    #define BILLOW_SAMPLES 3
                #else
                    #define BILLOW_SAMPLES 2
                #endif
                float metresPerEyeDepth=sqrt(1+dot(i.flow.zw,i.flow.zw));
                float width=(far-near)/BILLOW_SAMPLES;
                float tide=smoothstep(70.90,72.78,_UdonAfterimageRide.x);
                float shore=i.samplePos.w>.25 ? .48 : 3.6;
                half4 result=0;
                float weightedDepth=0;
                UNITY_UNROLL for(int j=0;j<BILLOW_SAMPLES;j++)
                {
                    float at=near+(j+.5)*width;
                    float above=i.water.x+i.water.y*at;
                    float bankTrim=lerp(1,smoothstep(.015,shore,above),tide);
                    half4 sample=SampleBillow(i,q+ray*at,width*metresPerEyeDepth*bankTrim);
                    half4 visible=(1-result.a)*sample;
                    weightedDepth+=visible.a*at;
                    result+=visible;
                }
                clip(result.a-1e-5);
                ScatterResult o;
                o.colour=result;
                o.depth=saturate((rcp(plane+weightedDepth/result.a)-_ZBufferParams.w)/_ZBufferParams.z);
                return o;
            }
            ENDCG
        }
    }
    Fallback Off
}
