Shader "Pyramid/Horus Inlay"
{
    Properties
    {
        _Tooling ("Hammering and mineral grain", 2D) = "gray" {}
        [PerRendererData] _HorusState ("West, east, opening time, solved", Vector) = (0,0,0,0)
        [PerRendererData] _LitSegments ("West/east lit segments and contact flashes", Vector) = (0,0,0,0)
        [PerRendererData] _SocketLight ("Lens illumination", Range(0,1)) = 0
        [PerRendererData] _SocketTint ("Lens colour", Color) = (0.29,0.84,0.77,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "DisableBatching"="True" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _Tooling;
            float4 _HorusState;
            float4 _LitSegments;
            half _SocketLight;
            half4 _SocketTint;
            struct Vertex
            {
                float4 position : POSITION;
                half3 normal : NORMAL;
                half4 metal : COLOR;
                float2 carving : TEXCOORD0;
                float2 radial : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Pixel
            {
                float4 pos : SV_POSITION;
                half3 finish : COLOR0;
                float3 local : TEXCOORD0;
                half4 tooling : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Pixel vert(Vertex v)
            {
                Pixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float kind = v.carving.x;
                float solved = _HorusState.w;
                float age = _HorusState.z;
                float west = _HorusState.x, east = _HorusState.y;
                float waking = max(west,east);
                float open = smoothstep(.05,1.02,age)*solved;
                float front = -v.position.z;
                float2 xy = v.position.xy;
                half3 teal = half3(.23,.88,.82), amber = half3(1,.63,.25), pearl = half3(1,.88,.59);
                half3 lightColour = pearl;
                half lit = 0;
                if (kind > .5 && kind < 2.5)
                {
                    bool western = kind < 1.5;
                    half power = western ? west : east;
                    lightColour = western ? teal : amber;
                    // Rim inlays carry a one-based index in UV2.x. The jewels and feathers use zero.
                    half2 ring = western ? _LitSegments.xz : _LitSegments.yw;
                    half trace = v.radial.x > 0
                        ? max(ring.y, saturate(ring.x + 1 - v.radial.x))
                        : smoothstep(v.carving.y*.55,v.carving.y*.55+.39,power);
                    lit = trace*(.89h+.065h*sin(_Time.y*2.3h-v.carving.y*5));
                }
                else if (kind > 2.5 && kind < 3.5)
                {
                    lightColour = lerp(lerp(amber,teal,west/max(.001,west+east)),pearl,solved);
                    lit = .24*waking+.44*open;
                }
                else if (kind > 3.5 && kind < 4.5)
                {
                    v.position.xy = float2(0,.17)+(xy-float2(0,.17))*(1+.63*open);
                    lightColour = lerp(lerp(amber,teal,west/max(.001,west+east)),pearl,open);
                    lit = waking*.73+.22*open;
                }
                else if (kind > 4.5 && kind < 5.5)
                {
                    float delay = .32*abs(sin(6.28318*v.carving.y))+.18;
                    float wave = smoothstep(delay,delay+.30,age)*(1-smoothstep(delay+.44,delay+1.18,age))*solved;
                    v.position.xy += v.radial*(.38*wave+.10*open);
                    lit = .89*wave+.31*open;
                }
                else if (kind > 5.5 && kind < 6.5)
                {
                    float2 q = xy-float2(0,.17);
                    float s,c; sincos(-.43*open,s,c);
                    v.position.xy = float2(0,.17)+float2(q.x*c-q.y*s,q.x*s+q.y*c)+v.radial*.26*open;
                    lit = .12*waking+.42*open;
                }
                else if (kind > 6.5 && kind < 7.5)
                {
                    // A single physical wave leaves the dial, then pinches down to an edge.
                    float t = saturate((age-.07)/1.30);
                    float width = smoothstep(0,.18,t)*(1-smoothstep(.61,1,t))*solved;
                    float r = length(xy);
                    v.position.xy = xy/max(.01,r)*(4.96+3.00*t+(r-5.615)*width);
                    v.position.z = -.05+(v.position.z+.05)*width;
                    lit = .98*width;
                }
                else if (kind > 7.5 && kind < 8.5)
                {
                    lightColour = _SocketTint.rgb;
                    lit = _SocketLight*(.85+.08*sin(_Time.y*2.6));
                }
                half3 n = normalize(v.normal);
                half3 key=normalize(half3(-.40h-v.position.x*.078h,.70h-v.position.y*.09h,-.78h));
                half grazed=saturate(dot(n,key));
                float3 world = mul(unity_ObjectToWorld,v.position).xyz;
                half3 view = normalize(UnityWorldSpaceViewDir(world));
                half3 wn = UnityObjectToWorldNormal(n);
                half rim = pow(1-saturate(abs(dot(wn,view))),3);
                half3 localView=normalize(mul((float3x3)unity_WorldToObject,view));
                half sheen=pow(saturate(dot(n,normalize(key+localView))),16);
                half metal=saturate((v.metal.r-v.metal.b)*3+.12h);
                half reliefDepth=saturate(.5h+front*.37h);
                half3 base=v.metal.rgb*(.30h+.69h*grazed+.12h*rim)*lerp(.85h,1.07h,reliefDepth);
                base+=half3(.30,.23,.15)*(sheen*.58h+rim*.19h)*metal;
                if(kind > 8.5 && kind < 9.5)base=v.metal.rgb*(.28h+.64h*grazed);
                if(kind < .5) base += half3(.15,.085,.035)*waking*saturate(front+.23)*(.2h+.8h*grazed);
                o.finish = lerp(base,lightColour*(.75+.25*grazed),saturate(lit));
                o.tooling=half4(lit,metal,kind,front);
                o.local = v.position.xyz;
                o.pos = UnityObjectToClipPos(v.position);
                return o;
            }
            half4 frag(Pixel i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // Fine tooling on the casting loses contrast as it gets smaller than a pixel.
                float grainPhase = dot(i.local,float3(16.1,65.6,11.4));
                half grain = .015h*sin(grainPhase+sin(i.local.x*12))*saturate(1-fwidth(grainPhase)*.32);
                half4 tool=tex2D(_Tooling,(i.local.xy+i.local.z*float2(.35,.57))*.46);
                half quiet=(1-saturate(i.tooling.x*.94h))*lerp(.43h,.72h,i.tooling.y);
                half patina=(tool.b-.50h)*.63h;
                half pits=(tool.r-.50h)*.29h+(tool.g-.50h)*.38h;
                half mineral=(tool.a-.53h)*.50h;
                half3 colour=i.finish*(1+quiet*(patina+pits+mineral*(1-i.tooling.y))+grain);
                half tarnish=saturate((.42h-tool.b)*2.1h)*i.tooling.y*quiet;
                colour=lerp(colour,colour*half3(.59,.84,.82),tarnish);
                colour=saturate(colour);
                #ifndef UNITY_COLORSPACE_GAMMA
                    colour=GammaToLinearSpace(colour);
                #endif
                return half4(colour,1);
            }
            ENDCG
        }
    }
    Fallback Off
}