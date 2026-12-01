using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Collections;
using Object=UnityEngine.Object;
using static AfterimageCrossing;

public static partial class BakeAnubisDuet
{
    sealed partial class Body
    {
        // The stance point is the ball of the foot. While loaded it is fixed to its
        // road station. In flight the heel folds, knee leads, then the shin opens.
        static readonly float[] SwingTime={0,.12f,.33f,.53f,.75f,.91f,1};
        static readonly Vector3[] Swing=new[]{
            new Vector3(-.433f,.018f,34),new Vector3(-.64f,.17f,58),
            new Vector3(-.45f,.53f,70),new Vector3(.12f,.58f,32),
            new Vector3(.54f,.36f,-9),new Vector3(.61f,.135f,-14),new Vector3(.47f,.018f,-7)};
        static Vector3 SwingAt(float u)
        {
            int i=0;while(i<SwingTime.Length-2 && u>SwingTime[i+1])i++;
            int a=Mathf.Max(0,i-1),b=Mathf.Min(Swing.Length-1,i+2);
            float dt=SwingTime[i+1]-SwingTime[i],f=Mathf.Clamp01((u-SwingTime[i])/dt);
            Vector3 m=(Swing[i+1]-Swing[a])*dt/(SwingTime[i+1]-SwingTime[a]);
            Vector3 n=(Swing[b]-Swing[i])*dt/(SwingTime[b]-SwingTime[i]);
            return Vector3.LerpUnclamped(Swing[i],Swing[i+1],f*f*(3-2*f))+(m*(1-f)-n*f)*(f*(1-f));
        }
        Mesh soleSample;
        SkinnedMeshRenderer footSkin;
        readonly List<Vector3> skinPoints=new List<Vector3>();
        readonly List<int>[] soles={new List<int>(),new List<int>()};
        readonly int[] balls=new int[2];
        readonly Vector3[] footGoals=new Vector3[2];
        readonly float[] plantWeight=new float[2];
        void BindSoles()
        {
            footSkin=root.GetComponentInChildren<SkinnedMeshRenderer>();soleSample=new Mesh();
            footSkin.BakeMesh(soleSample);soleSample.GetVertices(skinPoints);
            var weights=footSkin.sharedMesh.boneWeights;var skinBones=footSkin.bones;
            for(int k=0;k<2;k++){
                string side=k==0?"Left":"Right";float best=float.PositiveInfinity;
                var toes=bones[side+"Toes"];var foot=bones[side+"Foot"];
                for(int i=0;i<weights.Length;i++){
                    Transform b=skinBones[weights[i].boneIndex0];if(b!=foot && b!=toes)continue;
                    soles[k].Add(i);Vector3 p=footSkin.transform.TransformPoint(skinPoints[i]);
                    float err=(p-toes.position).sqrMagnitude+2f*Mathf.Abs(p.y-root.position.y);
                    if(err<best){best=err;balls[k]=i;}
                }
            }
        }
        internal void ReleaseSoles(){if(soleSample)Object.DestroyImmediate(soleSample);}
        void PlantSoles()
        {
            if(plantWeight[0]<=0 && plantWeight[1]<=0)return;
            footSkin.BakeMesh(soleSample);soleSample.GetVertices(skinPoints);
            for(int k=0;k<2;k++){
                if(plantWeight[k]<=0)continue;
                string side=k==0?"Left":"Right";
                Transform foot=bones[side+"Foot"],toes=bones[side+"Toes"];
                Vector3 contact=footSkin.transform.TransformPoint(skinPoints[balls[k]]);
                float floor=float.PositiveInfinity;
                foreach(int i in soles[k])floor=Mathf.Min(floor,footSkin.transform.TransformPoint(skinPoints[i]).y);
                contact.y=floor;
                Vector3 delta=(World(footGoals[k])-contact)*plantWeight[k];
                Quaternion sole=foot.rotation,tip=toes.rotation;
                Limb(side+"UpperLeg",side+"LowerLeg",side+"Foot",foot.position+delta,
                    Rig(new Vector3(k==0?-.09f:.09f,.08f,1)),false);
                foot.rotation=sole;toes.rotation=tip;
            }
        }
        internal void RunPose(float d,float age,bool joining)
        {
            Reset();root.localPosition=Vector3.zero;root.localRotation=Quaternion.identity;
            if(!soleSample)BindSoles();
            float count=StrideCount(d),phase=2*Mathf.PI*count,effort=Mathf.Clamp01(d/230f);
            float step=Mathf.Repeat(2*count,1f);
            float flight=E(step,.18f,.60f)*(1-E(step,.64f,1));
            float load=E(step,.0f,.12f)*(1-E(step,.14f,.42f));
            float twist=Mathf.Cos(phase-.16f),lean=25f+8f*effort+2.5f*load;
            Vector3 hips=new Vector3(.031f*twist,.795f+(.125f+.070f*effort)*flight-.046f*load,.012f);
            bones["Hips"].position=World(hips);
            Orient("Hips",Quaternion.Euler(10+2*load,12*twist,-4*Mathf.Sin(phase)));
            Orient("Spine",Quaternion.Euler(lean,-9*twist,4*Mathf.Sin(phase)));
            Orient("Chest",Quaternion.Euler(lean+5,-19*twist,5*Mathf.Sin(phase)));
            Orient("Neck",Quaternion.Euler(10,-6*twist,1.8f*Mathf.Sin(phase)));
            Orient("Head",Quaternion.Euler(6+3*load,-2.5f*twist,0));
            for(int k=0;k<2;k++){
                float side=k==0?-1:1, shift=.5f*k;
                string n=k==0?"Left":"Right";
                float plant=Mathf.Floor(count-shift)+shift,land=StrideMetres(plant),drop=d-land;
                Vector3 toe;
                if(drop<=ContactLength){
                    float contact=Mathf.Clamp01(drop/ContactLength);
                    toe=new Vector3(.47f-drop/DuetScale,.018f,Mathf.Lerp(-7,34,E(contact,.29f,1)));
                    plantWeight[k]=1;
                }else{
                    float swing=(drop-ContactLength)/(StrideMetres(plant+1)-land-ContactLength);
                    toe=SwingAt(swing);toe.y+=.10f*effort*Mathf.Pow(Mathf.Sin(Mathf.PI*swing),2);
                    plantWeight[k]=1-E(swing,0,.15f)+E(swing,.84f,1);
                }
                footGoals[k]=new Vector3(side*.116f,Mathf.Max(.003f,toe.y-.015f),toe.x);
                Quaternion sole=Quaternion.Euler(toe.z,side*5,0);
                Vector3 ball=points[n+"Toes"]-points[n+"Foot"];
                ball.y-=points[n+"Toes"].y;
                Vector3 ankle=new Vector3(side*.116f,toe.y,toe.x)-sole*ball;
                Limb(n+"UpperLeg",n+"LowerLeg",n+"Foot",World(ankle),Rig(new Vector3(side*.09f,.08f,1)),false);
                Orient(n+"Foot",sole);Orient(n+"Toes",Quaternion.Euler(Mathf.Min(0,toe.z)*.6f,side*4,0));

                float arm=-Mathf.Cos(phase-2*Mathf.PI*shift+.26f);
                Orient(n+"Shoulder",Quaternion.Euler(5,-17*twist,-side*(7+4*arm)));
                Vector3 grip=new Vector3(side*(.255f-.067f*arm),1.21f+arm*.254f+.083f*flight,
                    .17f+arm*(.405f+.057f*effort));
                Limb(n+"UpperArm",n+"LowerArm",n+"Hand",World(grip),Rig(new Vector3(side*.54f,-.43f,-.90f)),true);
                Vector3 line=bones[n+"Hand"].position-bones[n+"LowerArm"].position;
                Orient(n+"Hand",Quaternion.FromToRotation(Vector3.forward,(line.normalized+Vector3.forward*.36f).normalized));
            }
            PlantSoles();
            if(!joining)return;
            float w=E(age,0,SprintBlend);
            for(int i=0;i<joints.Length;i++){
                joints[i].localRotation=Quaternion.Slerp(source[i].localRotation,joints[i].localRotation,w);
                if(joints[i].name=="Hips")joints[i].localPosition=Vector3.Lerp(source[i].localPosition,joints[i].localPosition,w);
            }
        }
    }

    static float PlaceMarker(AfterimageCrossing ride,Transform pair)
    {
        // UV1 stores the scenery role and authoring station. The papyrus aperture
        // (16) has a raised electrum lip (8) that meets the dancer just before it.
        var bay=ride.bays.SelectMany(b=>b.GetComponentsInChildren<MeshFilter>(true)).First(m=>m.sharedMesh && m.sharedMesh.name=="Bay31");
        using(var data=Mesh.AcquireReadOnlyMeshData(bay.sharedMesh))
        using(var verts=new NativeArray<Vector3>(data[0].vertexCount,Allocator.Temp))
        using(var tag=new NativeArray<Vector2>(data[0].vertexCount,Allocator.Temp)){
            data[0].GetVertices(verts);data[0].GetUVs(1,tag);
            float station=float.PositiveInfinity;
            for(int i=0;i<tag.Length;i++)if(tag[i].x==16)station=Mathf.Min(station,tag[i].y);
            if(float.IsInfinity(station))throw new InvalidOperationException("The eye aperture was not found in Bay31.");
            Vector3 f=(ride.LanePoint(station+.25f,0)-ride.LanePoint(station-.25f,0)).normalized;
            float near=float.PositiveInfinity;
            for(int i=0;i<tag.Length;i++)if((tag[i].x==8 || tag[i].x==16) && Mathf.Abs(tag[i].y-station)<.025f){
                var p=ride.transform.InverseTransformPoint(bay.transform.TransformPoint(verts[i]));near=Mathf.Min(near,Vector3.Dot(p,f));}
            float lo=station-3,hi=station+3;
            for(int i=0;i<23;i++){float s=.5f*(lo+hi);if(Vector3.Dot(ride.LanePoint(s,0),f)<near)lo=s;else hi=s;}
            var marker=Child(pair,"Eye sprint marker");
            marker.localPosition=ride.LanePoint(.5f*(lo+hi),0);marker.localRotation=Quaternion.LookRotation(f);
            return ride.EyeStation(marker.localPosition);
        }
    }
    static Transform Child(Transform parent,string name)
    {
        var child=parent.Find(name);if(child)return child;
        child=new GameObject(name).transform;child.SetParent(parent,false);return child;
    }
    static void KeepStride(AnimatorController controller,AnimationClip clip)
    {
        var layer=controller.layers[0].stateMachine;
        var state=layer.states.Select(c=>c.state).FirstOrDefault(s=>s.name==clip.name);
        if(!state)state=layer.AddState(clip.name);state.motion=clip;EditorUtility.SetDirty(controller);
    }
    static void Strides(AfterimageCrossing ride,float marker,Animator rig,Animator dance)
    {
        var ctrl=(AnimatorController)dance.runtimeAnimatorController;
        byte[] score=ride.kickScore.bytes;var kicks=new float[score.Length/4];
        for(int i=0;i<kicks.Length;i++)kicks[i]=.001f*(score[4*i]|score[4*i+1]<<8|score[4*i+2]<<16);
        float max=0;var entries=new Body(rig,dance);
        for(int lane=0;lane<ride.floatStations.Length;lane++){
            var arc=ride.SprintArc(lane,marker);
            var m=ride.SprintMeasure(lane,marker,ride.score.clip.length,arc[arc.Length-1]);max=Mathf.Max(max,m.z);
            int beat=0;
            for(int i=0;i<=40;i++){
                float age=i/40f*SprintBlend;
                BakeAnubisWake.PoseAt(dance,1,score,kicks,ref beat,m.x+age);
                entries.RunPose(SprintMetres(age,m.w,m.y),age,true);
                entries.Record(DuetStart+lane+age);
            }
            Debug.Log($"Eye sprint lane {lane}: marker {marker:F4}, t0 {m.x:F5}, v0 {m.y:F5}, final {3*m.y:F5}, lane distance {m.z:F4}, duration {m.w:F5}.");
        }
        KeepStride(ctrl,entries.Save("Eye - plant and turn"));
        entries.ReleaseSoles();
        var stride=new Body(rig,dance);
        // Uniform travel samples also resolve the progressively shorter ground contacts.
        int samples=Mathf.CeilToInt(max/.18f);
        for(int i=0;i<=samples;i++){float d=i*.18f;stride.RunPose(d,0,false);stride.Record(DuetStart+d/StrideScale);}
        KeepStride(ctrl,stride.Save("Eye - running stride"));
        stride.ReleaseSoles();
    }

    static Texture2D PigmentThumbnail(Material m)
    {
        var view=RenderTexture.GetTemporary(64,64,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        var old=RenderTexture.active;
        try{
            Graphics.Blit(m.mainTexture,view);RenderTexture.active=view;
            var tex=new Texture2D(64,64,TextureFormat.RGBA32,false);
            tex.ReadPixels(new Rect(0,0,64,64),0,0);tex.Apply();return tex;
        }finally{RenderTexture.active=old;RenderTexture.ReleaseTemporary(view);}
    }
    static Mesh InkMesh(SkinnedMeshRenderer skin)
    {
        var original=skin.sharedMesh;
        var m=AssetDatabase.LoadAssetAtPath<Mesh>(Art+"Stride silhouette.asset");
        if(!m){m=new Mesh{name="Stride silhouette"};AssetDatabase.CreateAsset(m,Art+"Stride silhouette.asset");}
        m.Clear();var p=original.vertices;var uv=original.uv;var paint=new Color32[p.Length];
        var index=new List<int>();var rest=new List<Vector3>();var norm=original.normals;
        foreach(var point in p)rest.Add(skin.transform.parent.InverseTransformPoint(skin.transform.TransformPoint(point)));
        for(int k=0;k<original.subMeshCount;k++){
            var tex=PigmentThumbnail(skin.sharedMaterials[k]);int[] tris=original.GetTriangles(k);
            foreach(int i in tris){
                Color c=tex.GetPixelBilinear(uv[i].x,uv[i].y);
                paint[i]=new Color(Mathf.SmoothStep(0,1,Mathf.InverseLerp(.045f,.28f,c.r-c.b)),
                    Mathf.Clamp01(.27f*c.r+.60f*c.g+.13f*c.b),0,1);}
            index.AddRange(tris);Object.DestroyImmediate(tex);
        }
        m.vertices=p;m.normals=norm;m.colors32=paint;m.SetUVs(1,rest);m.uv=uv;
        m.bindposes=original.bindposes;m.boneWeights=original.boneWeights;m.SetTriangles(index,0);
        m.bounds=original.bounds;EditorUtility.SetDirty(m);return m;
    }
    static Material StrideInk(string name,bool currents)
    {
        string path=Art+name+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!mat){mat=new Material(Shader.Find("Pyramid/Stride ink")){name=name};AssetDatabase.CreateAsset(mat,path);}
        if(currents)mat.EnableKeyword("_STRIDE_CURRENT");else mat.DisableKeyword("_STRIDE_CURRENT");
        mat.SetFloat("_Cull",currents?0:2);mat.renderQueue=currents?3000:2996;
        mat.SetTexture("_Grain",AssetDatabase.LoadAssetAtPath<Texture2D>(Art+"Anubis slip mask.png"));
        EditorUtility.SetDirty(mat);return mat;
    }
    static void Ribbons(Transform group,Material ink)
    {
        var p=new List<Vector3>();var uv=new List<Vector4>();var ids=new List<int>();
        for(int j=0;j<9;j++){
            int start=p.Count;
            for(int n=0;n<=40;n++)for(int k=0;k<2;k++){
                p.Add(Vector3.zero);uv.Add(new Vector4(n*.1f,2*k-1,j,0));
                if(k!=0||n==40)continue;int a=start+2*n;
                ids.AddRange(new[]{a,a+1,a+2,a+2,a+1,a+3});
            }
        }
        // A modest number of separate chips born along the same wrist and ankle currents.
        var r=new System.Random(8191);
        for(int i=0;i<78;i++){
            int n=p.Count;float seed=(float)r.NextDouble();int joint=i%9;
            for(int k=0;k<4;k++){p.Add(new Vector3(k>=2?1:-1,k==1||k==2?1:-1,0));uv.Add(new Vector4(seed,0,joint,i<60?i+1:-(i-59)));}
            ids.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
        }
        var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(Art+"Stride filaments.asset");
        if(!mesh){mesh=new Mesh{name="Stride filaments"};AssetDatabase.CreateAsset(mesh,Art+"Stride filaments.asset");}
        mesh.Clear();mesh.SetVertices(p);mesh.SetUVs(0,uv);mesh.SetTriangles(ids,0);mesh.bounds=new Bounds(Vector3.zero,new Vector3(38,10,38));
        var obj=Child(group,"Trailing currents").gameObject;
        var mf=obj.GetComponent<MeshFilter>();if(!mf)mf=obj.AddComponent<MeshFilter>();mf.sharedMesh=mesh;
        var mr=obj.GetComponent<MeshRenderer>();if(!mr)mr=obj.AddComponent<MeshRenderer>();mr.sharedMaterial=ink;
        mr.shadowCastingMode=ShadowCastingMode.Off;mr.receiveShadows=false;mr.lightProbeUsage=LightProbeUsage.Off;
        mr.reflectionProbeUsage=ReflectionProbeUsage.Off;EditorUtility.SetDirty(mesh);
    }
    [MenuItem("Tools/Afterimage/Bake eye sprint and stride histories")]
    public static void BakeSprint()
    {
        var ride=Object.FindObjectOfType<AfterimageCrossing>(true);
        if(!ride)throw new InvalidOperationException("Open the ride scene to measure its eye and road.");
        var group=PrefabUtility.LoadPrefabContents(Pair);var samples=new GameObject("Stride authoring");
        try{
            group.SetActive(true);float marker=PlaceMarker(ride,group.transform);
            var right=group.transform.Find("Anubis right");
            var a=Object.Instantiate(right.gameObject,samples.transform,false).GetComponent<Animator>();
            var b=Object.Instantiate(right.gameObject,samples.transform,false).GetComponent<Animator>();
            a.cullingMode=b.cullingMode=AnimatorCullingMode.AlwaysAnimate;a.Rebind();b.Rebind();a.Update(0);b.Update(0);
            Strides(ride,marker,a,b);
            EndingOffer(ride,group.transform,marker,a,b);
            var hist=Child(group.transform,"Stride histories");
            var mesh=InkMesh(right.GetComponentInChildren<SkinnedMeshRenderer>(true));var ink=StrideInk("Stride ink",false);
            for(int k=0;k<4;k++){
                string name="Impression "+k;var copy=hist.Find(name);
                if(!copy){copy=Object.Instantiate(right.gameObject,hist,false).transform;copy.name=name;
                    Object.DestroyImmediate(copy.GetComponent<Animator>());}
                copy.localPosition=Vector3.zero;copy.localRotation=Quaternion.identity;
                var skin=copy.GetComponentInChildren<SkinnedMeshRenderer>(true);
                skin.sharedMesh=mesh;skin.sharedMaterials=new[]{ink};
                skin.shadowCastingMode=ShadowCastingMode.Off;skin.receiveShadows=false;skin.lightProbeUsage=LightProbeUsage.Off;
                skin.reflectionProbeUsage=ReflectionProbeUsage.Off;var bounds=mesh.bounds;bounds.Expand(5f);skin.localBounds=bounds;
                copy.gameObject.SetActive(false);
            }
            BindScoredArmatures(group.transform);
            Ribbons(hist,StrideInk("Stride current",true));hist.gameObject.SetActive(false);
            group.SetActive(false);PrefabUtility.SaveAsPrefabAsset(group,Pair);AssetDatabase.SaveAssets();
        }finally{Object.DestroyImmediate(samples);PrefabUtility.UnloadPrefabContents(group);}
    }
}

