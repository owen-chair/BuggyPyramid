using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static partial class BakeAnubisDuet
{
    static void BakeRiverApproach(AfterimageCrossing ride,Transform pair)
    {
        const float join=2268f; // original landscape ends at 25 * 95.22 - 112.5
        // The return gateway's stone and the chamber shell both intersect the water plane at local z=378.3.
        float wall=ride.routeLength-(ride.route[ride.route.Length-1].z-378.38f);
        var mat=AssetDatabase.LoadAssetAtPath<Material>(Art+"Moonlit river.mat");
        Transform reaches=pair.Find("River to the gateway");
        if(!reaches){reaches=new GameObject("River to the gateway").transform;reaches.SetParent(pair,false);}
        for(int i=0;i<ride.bays.Length;i++)
        {
            float lo=Mathf.Max(join,ride.firstMetres[i]),hi=Mathf.Min(wall,ride.lastMetres[i]);
            if(hi<=lo)continue;
            var bay=ride.bays[i].transform;
            var pts=new List<Vector3>();var uv=new List<Vector2>();var tags=new List<Vector2>();
            var colour=new List<Color32>();var tris=new List<int>();
            void Strip(int kind,byte light,Func<float,int,Vector2> section,Func<float,int,Vector2> tex)
            {
                int first=pts.Count,n=Mathf.CeilToInt((hi-lo)/4f);
                for(int j=0;j<=n;j++){
                    float s=Mathf.Lerp(lo,hi,j/(float)n),k=s/ride.routeLength*(ride.route.Length-1);
                    int a=Mathf.Min((int)k,ride.route.Length-2);float f=k-a,step=ride.routeLength/(ride.route.Length-1);
                    var centre=Vector3.LerpUnclamped(ride.route[a],ride.route[a+1],f*f*(3-2*f))+
                        (ride.tangents[a]*(1-f)-ride.tangents[a+1]*f)*(f*(1-f)*step);
                    var right=Vector3.Cross(Vector3.up,Vector3.Lerp(ride.tangents[a],ride.tangents[a+1],f).normalized);
                    for(int v=0;v<2;v++){
                        Vector2 xy=section(s,v);
                        pts.Add(bay.InverseTransformPoint(ride.transform.TransformPoint(centre+right*xy.x+Vector3.up*xy.y)));
                        uv.Add(tex(s,v));tags.Add(new Vector2(kind,s));colour.Add(new Color32(light,230,235,255));
                    }
                    if(j>0){int b=first+j*2;tris.Add(b-2);tris.Add(b);tris.Add(b-1);tris.Add(b);tris.Add(b+1);tris.Add(b-1);}
                }
            }
            for(int sign=-1;sign<=1;sign+=2)
            {
                float WaterX(float s,int v)=>sign*(v==0?4.73f:Mathf.Lerp(sign<0?89:86,58,E(s,join,2495)));
                Strip(0,255,(s,v)=>new Vector2(WaterX(s,v),-1.62f),(s,v)=>new Vector2(WaterX(s,v),s));
                float[] dx={0,0,-.38f,-.38f,.32f,1,4.4f},dy={-1.88f,.07f,.29f,.60f,.77f,8.8f,8.8f};
                for(int row=0;row<6;row++){
                    int tier=row;
                    Strip(tier==4?3:2,158,(s,v)=>{
                        float x=48+3.3f*Mathf.Sin(.018f*s+.42f*sign)+1.8f*Mathf.Sin(.036f*s+.97f*sign);
                        float y=dy[tier+v]+(tier+v>=5?.82f*Mathf.Sin(.025f*s):0);
                        return new Vector2(sign*(x+dx[tier+v]),y);},(s,v)=>new Vector2(s/(tier==4?39:12),v));
                }
                // Continue the distant masonry and painted vault behind the papyrus register.
                float[] skyX={66,66,59,51,38,20,0},skyY={-3,12,28,42,51,58,61};
                for(int row=0;row<skyX.Length-1;row++){
                    int tier=row;
                    Strip(5,255,(s,v)=>new Vector2(sign*skyX[tier+v],skyY[tier+v]),
                        (s,v)=>new Vector2(s*.01f,(skyY[tier+v]+3)/64));
                }
                for(int tier=0;tier<2;tier++){
                    int ridge=tier;
                    for(int row=0;row<2;row++){
                        int level=row;
                        Strip(4,(byte)(185-57*ridge),(s,v)=>{
                            float wave=Mathf.Sin(s*.009f+sign*1.4f+ridge*1.58f)+.45f*Mathf.Sin(s*.028f-.6f*sign)+.14f*Mathf.Sin(s*.098f+.18f*sign);
                            float height=10+6*ridge+(5.5f+1.3f*ridge)*wave;
                            int j=level+v;
                            return new Vector2(sign*(50+6*ridge+1.25f*Mathf.Cos(s*.021f)+3*j),j==0?-1.75f:(j==1?.52f:1)*height);
                        },(s,v)=>new Vector2(s*.022f,level+v==1?.46f:(level+v)*.5f));
                    }
                }
            }
            string name="Gateway water "+i,path=Art+name+".asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(!mesh){mesh=new Mesh{name=name};AssetDatabase.CreateAsset(mesh,path);}
            mesh.Clear();mesh.SetVertices(pts);mesh.SetUVs(0,uv);mesh.SetUVs(1,tags);mesh.SetColors(colour);mesh.SetTriangles(tris,0);
            EditorUtility.SetDirty(mesh);
            ReedMesh.Draw(reaches,bay.name,mesh,mat);
            Debug.Log("Gateway water "+bay.name+" from "+lo+" to "+hi);
        }
    }
}
