using System;
using System.Linq;
using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

public static partial class BakeAnubisWake
{
    // Three abutting time ranges keep 90 Hz dance samples inside the 1K texture limit.
    // Each page repeats its last pose at the start of the next for bilinear filtering.
    const int MapWidth=1024, PageRows=16, PosePages=3;
    static readonly HumanBodyBones[] StandingBones={
        HumanBodyBones.LeftUpperArm,HumanBodyBones.RightUpperArm,HumanBodyBones.LeftLowerArm,HumanBodyBones.RightLowerArm,
        HumanBodyBones.LeftHand,HumanBodyBones.RightHand,HumanBodyBones.LeftUpperLeg,HumanBodyBones.RightUpperLeg,
        HumanBodyBones.LeftFoot,HumanBodyBones.RightFoot,HumanBodyBones.LeftLowerLeg,HumanBodyBones.RightLowerLeg,
        HumanBodyBones.Hips,HumanBodyBones.Chest,HumanBodyBones.Head
    };

    // Sample the actual skinned heron's paint. The flight feathers and chasing gold are vertex colours.
    static void HeronMaterials(Transform pair,AfterimageCrossing ride)
    {
        var heron=ride.heron.GetComponent<SkinnedMeshRenderer>().sharedMesh;
        var targets=new[]{new Color32(44,117,127,255),new Color32(61,164,178,255),new Color32(144,217,211,255),
            new Color32(248,238,213,255),new Color32(239,206,138,255)};
        var names=new[]{"_HeronTeal","_HeronTurquoise","_HeronPale","_HeronIvory","_HeronGold"};
        using(var data=Mesh.AcquireReadOnlyMeshData(heron))
        using(var colours=new NativeArray<Color32>(heron.vertexCount,Allocator.Temp))
        {
            data[0].GetColors(colours);
            for(int i=0;i<targets.Length;i++)
            {
                int best=int.MaxValue;var goal=targets[i];
                foreach(var c in colours)
                {
                    int dr=c.r-goal.r,dg=c.g-goal.g,db=c.b-goal.b,err=dr*dr+dg*dg+db*db;
                    if(err<best){targets[i]=c;best=err;}
                }
            }
        }
        var left=pair.Find("Anubis left").GetComponentInChildren<SkinnedMeshRenderer>(true);
        var right=pair.Find("Anubis right").GetComponentInChildren<SkinnedMeshRenderer>(true);
        var originals=left.sharedMaterials;var painted=new Material[originals.Length];
        for(int i=0;i<originals.Length;i++)
        {
            string path=Art+"Heron enamel "+i+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m){m=new Material(originals[i]);AssetDatabase.CreateAsset(m,path);}
            else m.CopyPropertiesFromMaterial(originals[i]);
            m.name="Heron enamel "+i;
            m.DisableKeyword("_ANUBIS_SLIPSTREAM");m.EnableKeyword("_HERON_ENAMEL");
            for(int j=0;j<targets.Length;j++){
                Color c=targets[j];m.SetVector(names[j],PlayerSettings.colorSpace==ColorSpace.Linear?c.linear:c);}
            painted[i]=m;EditorUtility.SetDirty(m);
        }
        right.sharedMaterials=painted;
        PrefabUtility.RecordPrefabInstancePropertyModifications(right);
        Debug.Log("Standing Anubis heron pigments "+string.Join(", ",targets.Select(c=>ColorUtility.ToHtmlStringRGB(c))));
    }

    static Vector3 RoadSample(AfterimageCrossing ride,float metres,out Vector3 forward)
    {
        float k=Mathf.Clamp01(metres/ride.routeLength)*(ride.route.Length-1);
        int i=Mathf.Min((int)k,ride.route.Length-2);float f=k-i,step=ride.routeLength/(ride.route.Length-1);
        forward=Vector3.Lerp(ride.tangents[i],ride.tangents[i+1],f).normalized;
        return Vector3.LerpUnclamped(ride.route[i],ride.route[i+1],f*f*(3-2*f))
            +(ride.tangents[i]*(1-f)-ride.tangents[i+1]*f)*(f*(1-f)*step)
            +forward*Mathf.Max(0,metres-ride.routeLength);
    }

    static Texture2D BakeStandingMap(AfterimageCrossing ride,Animator dancer,out Vector4 song,out Vector4 road)
    {
        var score=ride.kickScore.bytes;var times=new float[score.Length/4];
        for(int i=0;i<times.Length;i++)times[i]=.001f*(score[4*i]|score[4*i+1]<<8|score[4*i+2]<<16);
        float start=times[AfterimageCrossing.FirstStroke]-1f,end=ride.score.clip.length;
        float baseS=AfterimageCrossing.ScoreDistance(start,end,ride.routeLength),cruise=25*ride.routeLength/(25*end-300f);
        float lo=baseS-5,hi=ride.routeLength+10;
        var origin=RoadSample(ride,lo,out var f0);
        song=new Vector4(start,1/(end-start),baseS,cruise);road=new Vector4(lo,1/(hi-lo),f0.x,f0.z);
        var anchors=Array.ConvertAll(StandingBones,dancer.GetBoneTransform);
        Transform frame=dancer.transform.parent;
        int height=PageRows*PosePages;
        var pixels=new Color[MapWidth*height];int beat=0;
        for(int page=0;page<PosePages;page++)for(int i=0;i<MapWidth;i++)
        {
            float column=i/(float)(MapWidth-1),t=Mathf.Lerp(start,end,(page+column)/PosePages);
            AfterimageCrossing.StageDancer(dancer.transform,1,t,Vector3.zero,Quaternion.identity);
            PoseAt(dancer,1,score,times,ref beat,t);
            // Store the deviation from cruise, keeping half-float precision during deceleration.
            float distance=AfterimageCrossing.ScoreDistance(t,end,ride.routeLength)-baseS-cruise*(t-start);
            for(int j=0;j<anchors.Length;j++){
                Vector3 p=frame.InverseTransformPoint(anchors[j].position);
                pixels[(page*PageRows+j)*MapWidth+i]=new Color(p.x,p.y,p.z,distance);}
            if(page==0){
                float s=Mathf.Lerp(lo,hi,column);
                Vector3 delta=RoadSample(ride,s,out var f)-origin-f0*(s-lo);
                pixels[15*MapWidth+i]=new Color(delta.x,delta.z,f.x,f.z);}
        }
        string path=Art+"Standing dance and road.asset";var map=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if(!map){map=new Texture2D(MapWidth,height,TextureFormat.RGBAHalf,false,true){name="Standing dance and road"};
            AssetDatabase.CreateAsset(map,path);}
        else if(map.width!=MapWidth || map.height!=height)map.Reinitialize(MapWidth,height,TextureFormat.RGBAHalf,false);
        map.filterMode=FilterMode.Bilinear;map.wrapMode=TextureWrapMode.Clamp;map.anisoLevel=0;
        map.SetPixels(pixels);map.Apply(false);EditorUtility.SetDirty(map);return map;
    }

    static Mesh PowerMesh(string name)
    {
        string path=Art+name+".asset";var m=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(!m){m=new Mesh{name=name};AssetDatabase.CreateAsset(m,path);}m.Clear();return m;
    }
    static Mesh Flecks(string name,bool eruption)
    {
        // Some flecks coast with the slipstream, others hang in the water-side air.
        // Both populations leave gaps, even at the crest of a recorded kick.
        const int steady=94,packetSize=16;
        int count=eruption?96:steady+packetSize;
        var p=new List<Vector3>();var c=new List<Color32>();var uv=new List<Vector4>();
        var shapes=new List<Vector4>();var seeds=new List<Vector2>();var triangles=new List<int>();
        var corners=new[]{new Vector2(-1,-1),new Vector2(-1,1),new Vector2(1,1),new Vector2(1,-1)};
        var r=new System.Random(eruption?1827:8537);float Roll()=>(float)r.NextDouble();
        for(int i=0;i<count;i++)
        {
            bool packet=!eruption && i>=steady;int kind=eruption?2:packet?1:0;
            int anchor=i%12;
            float delay=eruption?(i<63?0:.048f*Roll()):packet?.045f*Roll():.395f*(i+Roll())/steady;
            float life=eruption?Mathf.Lerp(.21f,.465f,Roll()):Mathf.Lerp(.208f,.355f,Roll());
            float seed=Roll(),angle=6.283185f*Mathf.Repeat(.618034f*i+.09f*Roll(),1);
            Vector3 radial=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle)*.91f,Mathf.Lerp(-.84f,.14f,Roll())).normalized;
            if(anchor>=8 && radial.y<-.17f)radial.y*=-.55f;
            bool streamer=i%7==0;
            float len=streamer?Mathf.Lerp(.24f,eruption?.56f:.43f,seed):Mathf.Lerp(.029f,eruption?.21f:.18f,seed*seed);
            float width=Mathf.Lerp(.007f,streamer?.025f:.020f,Roll())*(packet?1.17f:1f);
            float carry=streamer?0f:Mathf.Lerp(.08f,.90f,Roll());
            Color colour=SparkColor((i+kind)%4==0 || (eruption && i%13==0),r);
            int a=p.Count;
            foreach(var v in corners){
                p.Add(radial);c.Add(colour);uv.Add(new Vector4(v.x,v.y,delay,life));
                shapes.Add(new Vector4(len,width,anchor,kind));seeds.Add(new Vector2(seed,carry));}
            triangles.Add(a);triangles.Add(a+1);triangles.Add(a+2);triangles.Add(a);triangles.Add(a+2);triangles.Add(a+3);
        }
        var m=PowerMesh(name);m.SetVertices(p);m.SetUVs(0,uv);m.SetUVs(1,shapes);m.SetUVs(2,seeds);
        m.SetColors(c);m.SetTriangles(triangles,0);m.bounds=new Bounds(new Vector3(1.05f,1.05f,-3.95f),new Vector3(7.3f,5.0f,12.7f));
        EditorUtility.SetDirty(m);return m;
    }

    static Vector3 AirShell(float u,float v)
    {
        float theta=v*2*Mathf.PI,cap=Mathf.Min(1,u/.34f)*Mathf.PI*.5f;
        float aft=Mathf.Clamp01((u-.34f)/.66f),r=Mathf.Sin(cap),sn=Mathf.Sin(theta),cs=Mathf.Cos(theta);
        float trailing=Mathf.SmoothStep(0,1,aft);
        float y=Mathf.Lerp(1.02f,.84f,trailing)+sn*r*(.92f-.56f*trailing);
        float width=(.45f+.073f*sn)*(1-.62f*trailing);
        return new Vector3(cs*width*r,y,.68f-.64f*(1-Mathf.Cos(cap))-aft*(1.78f+.21f*Mathf.Cos(3*theta)));
    }
    static Mesh PressureShell()
    {
        const int rows=20,sides=20;int stride=sides+1;
        var p=new List<Vector3>();var n=new List<Vector3>();var uv=new List<Vector2>();var tris=new List<int>();
        for(int i=0;i<=rows;i++)for(int j=0;j<=sides;j++)
        {
            float u=i/(float)rows,v=j/(float)sides;p.Add(AirShell(u,v));uv.Add(new Vector2(u,v));
            float q=Mathf.Clamp(u,.005f,.995f);
            n.Add(Vector3.Cross(AirShell(q+.002f,v)-AirShell(q-.002f,v),AirShell(q,v+.002f)-AirShell(q,v-.002f)).normalized);
            if(i==rows||j==sides)continue;int a=i*stride+j,b=a+stride;
            if(i>0){tris.Add(a);tris.Add(b+1);tris.Add(a+1);}
            tris.Add(a);tris.Add(b);tris.Add(b+1);
        }
        var m=PowerMesh("Dancer pressure field");m.SetVertices(p);m.SetNormals(n);m.SetUVs(0,uv);m.SetTriangles(tris,0);
        m.bounds=new Bounds(new Vector3(1.05f,1,-.59f),new Vector3(3.4f,3.5f,4.8f));EditorUtility.SetDirty(m);
        return m;
    }
    static Material PowerMaterial(string name,string shader,Texture2D map,Vector4 span,Vector4 road)
    {
        string path=Art+name+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!mat){mat=new Material(Shader.Find(shader)){name=name};AssetDatabase.CreateAsset(mat,path);}
        mat.SetTexture("_DanceMap",map);mat.SetVector("_DanceSpan",span);
        if(mat.HasProperty("_RoadSpan"))mat.SetVector("_RoadSpan",road);
        if(mat.HasProperty("_Grain"))mat.SetTexture("_Grain",AssetDatabase.LoadAssetAtPath<Texture2D>(Art+"Anubis slip mask.png"));
        EditorUtility.SetDirty(mat);return mat;
    }
    static void DrawPower(Transform pair,string name,Mesh mesh,Material paint)
    {
        var child=pair.Find(name);
        if(!child){child=new GameObject(name).transform;child.SetParent(pair,false);}
        var mf=child.GetComponent<MeshFilter>();if(!mf)mf=child.gameObject.AddComponent<MeshFilter>();
        var mr=child.GetComponent<MeshRenderer>();if(!mr)mr=child.gameObject.AddComponent<MeshRenderer>();
        mf.sharedMesh=mesh;mr.sharedMaterial=paint;mr.shadowCastingMode=ShadowCastingMode.Off;mr.receiveShadows=false;
        mr.lightProbeUsage=LightProbeUsage.Off;mr.reflectionProbeUsage=ReflectionProbeUsage.Off;child.gameObject.SetActive(false);
    }

    [MenuItem("Tools/Afterimage/Bake standing Anubis power-up")]
    public static void BakeStandingPower()
    {
        var ride=Object.FindObjectOfType<AfterimageCrossing>(true);
        if(!ride)throw new InvalidOperationException("Open the Afterimage ride scene first.");
        string path=Art+"Anubis pair.prefab";var pair=PrefabUtility.LoadPrefabContents(path);
        var sampling=new GameObject("Standing performance sample");
        try
        {
            pair.SetActive(true);
            var actor=Object.Instantiate(pair.transform.Find("Anubis right").gameObject,sampling.transform,false);
            var dancer=actor.GetComponent<Animator>();dancer.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            dancer.enabled=true;dancer.Rebind();dancer.Update(0);
            var map=BakeStandingMap(ride,dancer,out var song,out var road);
            var sparks=PowerMaterial("Charged slipstream","Pyramid/Standing Anubis slipstream",map,song,road);
            var field=PowerMaterial("Dancer pressure field","Pyramid/Dancer pressure field",map,song,road);
            DrawPower(pair.transform,"Charged slipstream",Flecks("Charged slipstream",false),sparks);
            DrawPower(pair.transform,"First stroke eruption",Flecks("First stroke eruption",true),sparks);
            DrawPower(pair.transform,"Dancer pressure field",PressureShell(),field);
            HeronMaterials(pair.transform,ride);
            pair.SetActive(false);PrefabUtility.SaveAsPrefabAsset(pair,path);AssetDatabase.SaveAssets();
        }
        finally{Object.DestroyImmediate(sampling);PrefabUtility.UnloadPrefabContents(pair);}
        BakeAnubisDuet.BakeSprint();
    }
}
