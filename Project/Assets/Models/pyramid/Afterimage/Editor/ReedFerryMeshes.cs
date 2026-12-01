using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class BakeAnubisDuet
{
    sealed class ReedMesh
    {
        readonly List<Vector3> positions=new List<Vector3>();
        readonly List<Vector2> coords=new List<Vector2>();
        readonly List<Color32> colors=new List<Color32>();
        readonly List<int> triangles=new List<int>();
        static readonly Color32 Amber=new Color32(231,148,51,255), Gold=new Color32(255,211,111,255),
            Pale=new Color32(255,245,191,255), Enamel=new Color32(18,136,157,255), Cyan=new Color32(58,227,250,255);

        void Vertex(Vector3 p,float x,float y,Color32 c){positions.Add(p);coords.Add(new Vector2(x,y));colors.Add(c);}
        void Quad(int a,int b,int c,int d){triangles.Add(a);triangles.Add(b);triangles.Add(c);triangles.Add(c);triangles.Add(b);triangles.Add(d);}
        Mesh Save(string name,List<Vector3> normals=null)
        {
            string path=Art+name+".asset";Mesh m=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!m){m=new Mesh{name=name};AssetDatabase.CreateAsset(m,path);}
            m.Clear();m.SetVertices(positions);m.SetUVs(0,coords);m.SetColors(colors);m.SetTriangles(triangles,0);
            if(normals==null)m.RecalculateNormals();else m.SetNormals(normals);
            m.RecalculateBounds();
            if(float.IsNaN(m.bounds.size.sqrMagnitude) || float.IsInfinity(m.bounds.size.sqrMagnitude))throw new InvalidOperationException("Invalid reed mesh "+name);
            EditorUtility.SetDirty(m);return m;
        }
        void Ring(float z,float x,float y,Color32 paint,bool connect)
        {
            int start=positions.Count;
            for(int i=0;i<=12;i++)
            {
                float a=i*Mathf.PI/6;
                Vertex(new Vector3(x*Mathf.Cos(a),y*Mathf.Sin(a),z),(z+.105f)/2.04f,i/12f,paint);
                if(connect && i>0)Quad(start+i-14,start+i-13,start+i-1,start+i);
            }
        }
        static Mesh Oar()
        {
            var m=new ReedMesh();m.Ring(-.105f,.002f,.002f,Gold,false);
            m.Ring(-.09f,.044f,.044f,Gold,true);m.Ring(-.067f,.036f,.036f,Amber,true);
            m.Ring(.06f,.03f,.03f,Amber,true);m.Ring(.075f,.043f,.043f,Gold,true);
            m.Ring(.091f,.041f,.041f,Enamel,true);m.Ring(.108f,.031f,.031f,Gold,true);
            m.Ring(1.13f,.022f,.022f,Amber,true);m.Ring(1.14f,.035f,.035f,Gold,true);
            m.Ring(1.16f,.035f,.035f,Enamel,true);m.Ring(1.18f,.032f,.032f,Gold,true);
            // Fluted lotus blade: raised midrib, inset turquoise channels and a gilded cutting edge on both faces.
            float[] zs={1.18f,1.29f,1.51f,1.68f,1.81f,1.93f};
            float[] widths={.027f,.074f,.141f,.153f,.092f,.003f};
            float[] cuts={-1,-.86f,-.48f,-.37f,-.075f,0,.075f,.37f,.48f,.86f,1};
            for(int face=-1;face<=1;face+=2)
            {
                int offset=m.positions.Count;
                for(int i=0;i<zs.Length;i++)for(int j=0;j<cuts.Length;j++)
                {
                    float u=cuts[j],w=widths[i],d=Mathf.Abs(u);
                    float x=face*(.001f+w*(.11f*(1-d)+.115f*Mathf.Exp(-24*d)));
                    Color32 c=j==0||j==10||j==5?Pale:j==2||j==8?Enamel:j==3||j==7?Cyan:Amber;
                    m.Vertex(new Vector3(x,w*u,zs[i]),(zs[i]+.105f)/2.04f,.5f+.5f*u,c);
                    int k=offset+i*cuts.Length+j;
                    if(i>0 && j>0)m.Quad(k-cuts.Length-1,k-cuts.Length,k-1,k);
                }
            }
            return m.Save("Lotus scull");
        }

        // A single family of sections from the stagnation point to the open, water-skimming tail.
        // Concentrating rings around the cap keeps the compressed leading edge round in silhouette.
        static Vector3 PressureSurface(float station,float angle)
        {
            const float cap=.32f, noseHeight=1.12f;
            float a=Mathf.PI*.5f*Mathf.Clamp01(station/cap);
            float radius=Mathf.Sin(a), tail=Mathf.Clamp01((station-cap)/(1f-cap));
            float up=Mathf.Sin(angle), side=Mathf.Cos(angle);
            float fan=Mathf.SmoothStep(0,1,tail), low=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.04f,1f,tail));
            // An ogive with a small rounded tip. Only the bow is pinched, so the crown
            // and the field beside the seated figure keep their full cross section.
            float section=radius*(.44f+.56f*radius);
            float roof=Mathf.Lerp(noseHeight,3.31f,section);
            roof=Mathf.Lerp(roof,-.28f+.16f*Mathf.Cos(3*angle+.5f),low);
            float keel=Mathf.Lerp(noseHeight,-.99f,section);
            float width=4.38f*section*(1f-.49f*fan);
            float streamLength=2.05f*Mathf.Cos(3*angle+.6f)+.91f*Mathf.Sin(2*angle-1.1f);
            float tip=Mathf.Pow(1f-radius*radius,5);
            return new Vector3(width*side*(1f-.15f*up),
                Mathf.Lerp(keel,roof,.5f+.5f*up),
                7.82f+.82f*tip-6.75f*(1f-Mathf.Cos(a))-18.8f*tail-streamLength*tail*tail);
        }

        static Mesh PressureField()
        {
            const int sections=46,sectors=36,stride=sectors+1;
            var m=new ReedMesh();
            var normals=new List<Vector3>((sections+1)*stride);
            for(int i=0;i<=sections;i++)for(int j=0;j<=sectors;j++)
            {
                float u=i/(float)sections,v=j/(float)sectors,angle=2*Mathf.PI*(v-.25f);
                var p=PressureSurface(u,angle);
                var along=PressureSurface(Mathf.Min(1,u+.001f),angle)-PressureSurface(Mathf.Max(0,u-.001f),angle);
                var across=PressureSurface(u,angle+.001f)-PressureSurface(u,angle-.001f);
                // The cross product of the raw differences can fall below Unity's
                // normalization threshold at the tight bow and the flattened tail.
                normals.Add(i==0 ? Vector3.forward : Vector3.Cross(along.normalized,across.normalized).normalized);
                m.Vertex(p,u,v,Color.white);
                if(i==0 || j==0)continue;
                int k=i*stride+j;
                if(i==1){m.triangles.Add(k-stride-1);m.triangles.Add(k-1);m.triangles.Add(k);}
                else m.Quad(k-stride-1,k-1,k-stride,k);
            }
            var mesh=m.Save("Winged prow",normals);
            // Accommodate crest expansion and the downstream displacement of the tail.
            var bounds=mesh.bounds;bounds.Expand(new Vector3(3f,2.4f,3.4f));mesh.bounds=bounds;
            return mesh;
        }

        static Mesh Spray()
        {
            var m=new ReedMesh();
            const int steps=9;
            for(int k=0;k<3;k++)
            {
                int first=m.positions.Count;
                float seed=k*.41f,angle=-.32f+k*.39f;
                for(int i=0;i<=steps;i++)for(int j=0;j<3;j++)
                {
                    float u=i/(float)steps,v=j-1,arch=Mathf.Sin(Mathf.PI*u);
                    float distance=(1.20f-.26f*seed)*u, width=(.014f+.083f*arch)*(1-.74f*u);
                    var p=new Vector3(distance*Mathf.Sin(angle)+v*width,
                        .023f+(.19f+.10f*seed)*arch+.035f*u+.03f*(1-v*v)*arch,
                        -distance*Mathf.Cos(angle));
                    m.Vertex(p,u,v,new Color(seed,1,0,1));
                    int idx=first+i*3+j;
                    if(i>0 && j>0)m.Quad(idx-4,idx-3,idx-1,idx);
                }
            }
            var mesh=m.Save("Oar water crescent");
            var bounds=mesh.bounds;bounds.Expand(new Vector3(.48f,.26f,.65f));mesh.bounds=bounds;
            return mesh;
        }
        static Mesh Fizz()
        {
            var m=new ReedMesh();var random=new System.Random(921);
            float R()=>(float)random.NextDouble();
            for(int i=0;i<75;i++){
                float t=i<21?R()*.085f:R(),a=R()*2*Mathf.PI,r=.032f+.13f*R();
                Vector3 q=new Vector3(r*Mathf.Sin(a),r*Mathf.Cos(a),t*1.93f);
                Vector3 w=new Vector3(.008f+.015f*R(),.007f,0),length=new Vector3(q.x*.31f,q.y*.31f,.024f+.075f*R());
                int j=m.positions.Count;float seed=R();var c=i%4==0?Cyan:i%3==0?Pale:Gold;
                m.Vertex(q-w,t,seed,c);m.Vertex(q+length,t,seed,c);m.Vertex(q-length,t,seed,c);m.Vertex(q+w,t,seed,c);m.Quad(j,j+1,j+2,j+3);
            }
            return m.Save("Reed gathering flecks");
        }
        static Material Paint(string name,string shader)
        {
            string path=Art+name+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!mat){mat=new Material(Shader.Find(shader)){name=name};AssetDatabase.CreateAsset(mat,path);}
            mat.shader=Shader.Find(shader);
            EditorUtility.SetDirty(mat);return mat;
        }
        internal static Transform Draw(Transform root,string name,Mesh mesh,Material mat)
        {
            var tr=root.Find(name);if(!tr){tr=new GameObject(name).transform;tr.SetParent(root,false);}
            var filter=tr.GetComponent<MeshFilter>();if(!filter)filter=tr.gameObject.AddComponent<MeshFilter>();
            var renderer=tr.GetComponent<MeshRenderer>();if(!renderer)renderer=tr.gameObject.AddComponent<MeshRenderer>();
            filter.sharedMesh=mesh;renderer.sharedMaterial=mat;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            return tr;
        }
        internal static void Build(Transform pair,Body body)
        {
            var metal=Paint("Summoned electrum","Pyramid/Inscribed scull");
            metal.SetTexture("_SlipMask",AssetDatabase.LoadAssetAtPath<Texture2D>(Art+"Anubis slip mask.png"));metal.EnableKeyword("_REED_FORMING");
            var aura=Paint("Ferry pinions","Pyramid/Sculling surge");
            var sparks=Paint("Reed spark front","Pyramid/Reed light");sparks.SetFloat("_Kind",1);
            var contact=Paint("Blade spray","Pyramid/Sculling surge");
            contact.EnableKeyword("_BLADE_SPRAY");
            aura.SetTexture("_Grain",metal.GetTexture("_SlipMask"));
            contact.SetTexture("_Grain",metal.GetTexture("_SlipMask"));
            var oar=Oar();var fizz=Fizz();for(int i=0;i<2;i++)body.Attach(i,oar,fizz,metal,sparks);
            Draw(pair,"Winged prow",PressureField(),aura).gameObject.SetActive(false);
            var fan=Spray();
            for(int i=0;i<2;i++){var splash=Draw(pair,i==0?"Port water fan":"Starboard water fan",fan,contact);
                splash.localScale=new Vector3(i==0?-1:1,1,1);splash.gameObject.SetActive(false);}
        }
    }
}
