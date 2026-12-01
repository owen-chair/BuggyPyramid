using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using static AfterimageCrossing;

// Author in the rider's moving frame. Bake the two-bone solves to native skeletal
// curves, so holding a contact in VR costs no runtime IK and requires no history.
public static partial class BakeAnubisDuet
{
    const string Art = "Assets/Models/pyramid/Afterimage/";
    const string Pair = Art+"Anubis pair.prefab";
    const string Model = "Assets/Models/anubis/Anubis humanoid.fbx";
    const float Scale = 2f/1.839705f; // two-metre authoring rig; the ride sizes the entire duet instance
    static readonly Vector3 Up=Vector3.up;
    static float E(float t,float a,float b) => EaseCue(t,a,b);
    static Vector3 Mix(Vector3 a,Vector3 b,float w) => Vector3.Lerp(a,b,w);

    sealed partial class Body
    {
        internal Transform root;
        readonly Dictionary<string,Transform> bones = new Dictionary<string,Transform>();
        readonly Dictionary<string,Quaternion> rest = new Dictionary<string,Quaternion>();
        readonly Dictionary<string,Vector3> points = new Dictionary<string,Vector3>();
        readonly Transform[] joints, source;
        readonly Quaternion[] localBind;
        readonly Vector3[] bindPosition;
        internal readonly List<float> times = new List<float>();
        readonly List<float>[] channels;
        readonly Quaternion[] prior;

        internal Body(Animator a,Animator dance)
        {
            root=a.transform;
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(Model).transform;
            joints=Enumerable.Range(0,(int)HumanBodyBones.LastBone).Select(i=>a.GetBoneTransform((HumanBodyBones)i)).Where(x=>x).ToArray();
            string[] paths=joints.Select(b=>AnimationUtility.CalculateTransformPath(b,root)).ToArray();
            source=paths.Select(p=>dance.transform.Find(p)).ToArray();
            localBind=paths.Select(p=>model.Find(p).localRotation).ToArray();
            bindPosition=paths.Select(p=>model.Find(p).localPosition).ToArray();
            Reset();
            foreach(var b in joints)
            {
                bones.Add(b.name,b);
                rest.Add(b.name,Quaternion.Inverse(root.rotation)*b.rotation);
                points.Add(b.name,root.InverseTransformPoint(b.position)*Scale);
            }
            prior=new Quaternion[joints.Length];
            channels=Enumerable.Range(0,4*joints.Length+3).Select(i=>new List<float>()).ToArray();
        }
        void Reset(){for(int i=0;i<joints.Length;i++){joints[i].localRotation=localBind[i];joints[i].localPosition=bindPosition[i];}}
        Vector3 Rig(Vector3 v) => root.rotation*v;
        Vector3 World(Vector3 metres) => root.position+Rig(metres);
        void Orient(string name,Quaternion offset){bones[name].rotation=root.rotation*offset*rest[name];}

        void Limb(string first,string second,string end,Vector3 target,Vector3 pole,bool arm)
        {
            var a=bones[first];var b=bones[second];var c=bones[end];
            Vector3 reach=target-a.position, axis=reach.normalized;
            float l1=(points[first]-points[second]).magnitude,l2=(points[second]-points[end]).magnitude;
            float length=Mathf.Clamp(reach.magnitude,Mathf.Abs(l1-l2)+.0003f,l1+l2-.0003f);
            float along=(l1*l1-l2*l2+length*length)/(2f*length);
            Vector3 bend=Vector3.ProjectOnPlane(pole,axis).normalized;
            Vector3 mid=a.position+axis*along+bend*Mathf.Sqrt(Mathf.Max(0,l1*l1-along*along));
            Vector3 tip=a.position+axis*length;
            if(arm)
            {
                // Put the elbow hinge in the bend plane to preserve upper-arm roll.
                Vector3 normal=Vector3.Cross(mid-a.position,tip-mid).normalized;
                Vector3 u=(mid-a.position).normalized, v=(tip-mid).normalized;
                Vector3 bind=(points[second]-points[first]).normalized;
                Quaternion basis=Quaternion.Inverse(Quaternion.LookRotation(bind,Vector3.forward));
                a.rotation=Quaternion.LookRotation(u,Vector3.Cross(normal,u))*basis*rest[first];
                b.rotation=Quaternion.LookRotation(v,Vector3.Cross(normal,v))*basis*rest[second];
            }
            else
            {
                a.rotation=Quaternion.FromToRotation(b.position-a.position,mid-a.position)*a.rotation;
                b.rotation=Quaternion.FromToRotation(c.position-b.position,tip-mid)*b.rotation;
            }
        }

        internal void Pose(float t,int side)
        {
            Reset();
            StageDancer(root,side,Mathf.Min(t,Takeoff),Vector3.zero,Quaternion.identity);
            float release=E(t,OpenWord,OpenWord+.85f);
            float compress=side==0 ? E(t,OpenWord+.42f,Takeoff-.19f)*(1-E(t,Takeoff-.19f,Takeoff+.09f)) : 0;
            float u=side==0 ? Mathf.InverseLerp(Takeoff,Landing,t) : 0;
            float tuck=E(u,.05f,.37f)*(1-E(u,.61f,.88f));
            float seated=E(u,.64f,.97f);
            float sink=side==0 ? E(t,Landing-.04f,Landing+.13f)*(1-E(t,Landing+.13f,DuetEnd)) : 0;
            float pulse=.5f+.5f*Mathf.Cos((t-UpperBlue)*11.62f);
            float absorb=Mathf.Sin(Mathf.PI*Mathf.Clamp01((t-UpperBlue)/.38f))+.65f*Mathf.Sin(Mathf.PI*Mathf.Clamp01((t-LowerBlue)/.34f));
            float lean=(1-release);
            float hipHeight=.90f-.087f*lean-.024f*absorb-.018f*pulse*lean-.25f*compress+.005f*seated-.037f*sink;
            float forward= .095f*lean-.088f*compress;
            Vector3 hip=new Vector3(0,hipHeight,forward);
            bones["Hips"].position=World(hip);
            Orient("Hips",Quaternion.Euler(7*lean+16*compress+18*tuck,0,0));
            Orient("Spine",Quaternion.Euler(15*lean+25*compress+31*tuck+8*seated,0,0));
            Orient("Chest",Quaternion.Euler(22*lean+32*compress+48*tuck+13*seated+6*sink,0,0));
            Orient("Neck",Quaternion.Euler(-4+15*lean+17*tuck,(side==0?1:-1)*16*lean+(side==1?14*release:0),0));
            Orient("Head",Quaternion.Euler(-7+9*lean+20*tuck+8*seated,(side==0?1:-1)*29*lean+(side==1?23*release:0),0));
            for(int k=0;k<2;k++)
            {
                string n=k==0?"Left":"Right";float sign=k==0?-1:1;
                bool upper=k==side;
                float spread=(upper?-.32f:.24f)*lean;
                Vector3 ankle=new Vector3(sign*(.14f+.032f*lean),.102f,spread-.035f);
                ankle=Mix(ankle,hip+new Vector3(sign*.17f,-.31f,.18f),tuck);
                // The curved planking under the outer toes is .50 hull units below the bench.
                // Keep the feet planted as the pelvis settles onto the seat.
                float deckAnkle = .775f - .50f*(ReedFerryScale/DuetScale) + points[n+"Foot"].y;
                ankle=Mix(ankle,new Vector3(sign*.155f,deckAnkle,.52f),seated);
                Vector3 step=World(ankle);
                if(t < UpperBlue)
                {
                    float stride=upper ? E(t,DuetStart+.96f,UpperBlue-.31f) : E(t,DuetStart+.26f,DuetStart+1.33f);
                    float skew=(side==0?1:-1)*(.40f*stride-(1.05f-DuetSpacing(t,side)));
                    step+=new Vector3(skew,.082f*Mathf.Sin(Mathf.PI*stride),0);
                }
                Limb(n+"UpperLeg",n+"LowerLeg",n+"Foot",step,Rig(new Vector3(sign*.18f,0,1)),false);
                Orient(n+"Foot",Quaternion.Euler(26*tuck-6*seated,sign*7,0));

                float hit=upper?UpperBlue:LowerBlue;
                float approach=E(t,upper?DuetStart+.13f:UpperBlue+.4f,hit);
                Vector3 normal=(side==0?Vector3.right:Vector3.left);
                Vector3 finger=upper ? new Vector3(0,.99f,.11f).normalized : new Vector3(0,.95f,-.30f).normalized;
                Vector3 contact=PalmPoint(upper);
                // Centre of the fleshy palm, measured forward of the wrist, on its underside.
                Vector3 palmNormal=(k==0 ? new Vector3(-.22f,-.89f,-.27f) : new Vector3(.27f,-.92f,-.21f)).normalized;
                Vector3 knuckles=Vector3.ProjectOnPlane(sign*Vector3.right,palmNormal).normalized;
                Quaternion bindHand=Quaternion.Inverse(Quaternion.LookRotation(knuckles,palmNormal));
                Quaternion pressFrame=Quaternion.LookRotation(finger,normal)*bindHand;
                Vector3 pad=(k==0 ? new Vector3(-.071f,-.012f,-.003f) : new Vector3(.059f,-.010f,-.009f))*Scale;
                Vector3 held=contact-pressFrame*pad;
                Vector3 start=World(new Vector3(sign*(upper?.33f:.21f),upper?1.72f:1.10f,upper?-.16f:.36f));
                Vector3 wrist=Mix(start,held,approach);
                wrist.y+=(upper?.19f:-.11f)*Mathf.Sin(Mathf.PI*approach);
                Vector3 open=World(new Vector3(sign*.19f,upper?1.86f:1.31f,upper?-.34f:.43f));
                wrist=Mix(wrist,open,release);
                wrist=Mix(wrist,World(hip+new Vector3(sign*.25f,-.16f,-.27f)),compress);
                float throwArms=side==0?E(t,Takeoff-.15f,Takeoff+.10f)*(1-E(u,.13f,.36f)):0;
                wrist=Mix(wrist,World(hip+new Vector3(sign*.22f,.83f,.11f)),throwArms);
                wrist=Mix(wrist,World(hip+new Vector3(sign*.20f,.20f,.37f)),tuck);
                wrist=Mix(wrist,World(hip+new Vector3(sign*.18f,.18f,.39f)),seated);
                string ua=n+"UpperArm",la=n+"LowerArm",h=n+"Hand";
                Vector3 pole=Rig(new Vector3(sign*(upper?.70f:.52f),upper?.27f:-.85f,-.62f));
                Orient(n+"Shoulder",Quaternion.Euler(20*lean,0,0)*Quaternion.AngleAxis(-sign*40*lean,Up)*Quaternion.AngleAxis(sign*(upper?33:4)*lean,Vector3.forward));
                Limb(ua,la,h,wrist,pole,true);
                Quaternion press=pressFrame*rest[h];
                Vector3 fan=upper ? new Vector3(sign*.26f,.78f,-.57f) : new Vector3(sign*.21f,.12f,.95f);
                Quaternion openHand=root.rotation*Quaternion.LookRotation(fan,upper?Vector3.down:Up)*bindHand*rest[h];
                Quaternion lap=root.rotation*Quaternion.LookRotation(new Vector3(0,-.45f,.89f),Vector3.down)*bindHand*rest[h];
                bones[h].rotation=Quaternion.Slerp(Quaternion.Slerp(openHand,press,approach*(1-release)),lap,Mathf.Max(tuck,seated));
            }

            float weight=E(t,DuetStart,DuetStart+.86f);
            if(side==1)weight*=1-E(t,Takeoff+.25f,DuetEnd);
            for(int i=0;i<joints.Length;i++)
            {
                joints[i].localRotation=Quaternion.Slerp(source[i].localRotation,joints[i].localRotation,weight);
                if(joints[i].name=="Hips")joints[i].localPosition=Mix(source[i].localPosition,joints[i].localPosition,weight);
            }
        }

        internal void Record(float t)
        {
            times.Add(t-DuetStart);
            for(int i=0;i<joints.Length;i++)
            {
                var q=joints[i].localRotation;
                if(times.Count>1 && Quaternion.Dot(q,prior[i])<0)q=new Quaternion(-q.x,-q.y,-q.z,-q.w);
                prior[i]=q;
                for(int c=0;c<4;c++)channels[4*i+c].Add(q[c]);
            }
            for(int c=0;c<3;c++)channels[4*joints.Length+c].Add(bones["Hips"].localPosition[c]);
        }
        internal AnimationClip Save(string name)
        {
            var clip=new AnimationClip {name=name,legacy=false,frameRate=30,wrapMode=WrapMode.ClampForever};
            for(int j=0;j<channels.Length;j++)
            {
                bool position=j>=4*joints.Length;
                var b=position?bones["Hips"]:joints[j/4];
                string prop=(position?"localPosition.":"localRotation.")+"xyzw"[j%4];
                float[] value=channels[j].ToArray();var keys=new SortedSet<int>{0,times.Count-1};
                void Reduce(int a,int e)
                {
                    float error=.00018f;int split=-1;
                    for(int i=a+1;i<e;i++)
                    {
                        float d=Mathf.Abs(value[i]-Mathf.Lerp(value[a],value[e],(times[i]-times[a])/(times[e]-times[a])));
                        if(d>error){error=d;split=i;}
                    }
                    if(split>=0){keys.Add(split);Reduce(a,split);Reduce(split,e);}
                }
                Reduce(0,times.Count-1);
                var curve=new AnimationCurve(keys.Select(i=>new Keyframe(times[i],value[i])).ToArray());
                for(int i=0;i<curve.length;i++){AnimationUtility.SetKeyLeftTangentMode(curve,i,AnimationUtility.TangentMode.Linear);AnimationUtility.SetKeyRightTangentMode(curve,i,AnimationUtility.TangentMode.Linear);}
                // Sampling the armature child bypasses humanoid retargeting on the actor.
                clip.SetCurve(AnimationUtility.CalculateTransformPath(b,root.Find("Anubis rig")),typeof(Transform),prop,curve);
            }
            string path=Art+name+".anim";var priorClip=AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if(!priorClip){AssetDatabase.CreateAsset(clip,path);return clip;}
            EditorUtility.CopySerialized(clip,priorClip);UnityEngine.Object.DestroyImmediate(clip);return priorClip;
        }
    }

    // Player builds require an Animator on the exact root passed to SampleAnimation.
    // An empty, disabled Animator supplies the binding without ticking a second controller.
    internal static void BindScoredArmatures(Transform pair)
    {
        foreach (var root in pair.GetComponentsInChildren<Transform>(true))
        {
            if (root.name != "Anubis rig" || root.GetComponent<Animator>()) continue;
            var binding = root.gameObject.AddComponent<Animator>();
            binding.applyRootMotion = false;
            binding.enabled = false;
        }
    }

    [MenuItem("Tools/Afterimage/Bake palm duet and ferry landing")]
    public static void Bake()
    {
        var group=PrefabUtility.LoadPrefabContents(Pair);
        try
        {
            group.SetActive(true);
            var score=File.ReadAllBytes(Art+"Afterimage kick score.bytes");
            var beats=Enumerable.Range(0,score.Length/4).Select(i=>.001f*(score[4*i]|score[4*i+1]<<8|score[4*i+2]<<16)).ToArray();
            var frames=new SortedSet<float>{DuetStart,UpperBlue,LowerBlue,OpenWord,Takeoff,Landing,DuetEnd};
            for(int f=1;DuetStart+f/30f<DuetEnd;f++)frames.Add(DuetStart+f/30f);
            for(int i=0;i<2;i++)
            {
                var root=group.transform.Find(i==0?"Anubis left":"Anubis right");
                root.localScale=Vector3.one*Scale;
                var a=root.GetComponent<Animator>();var sample=UnityEngine.Object.Instantiate(root.gameObject);
                try
                {
                    var dancer=sample.GetComponent<Animator>();dancer.cullingMode=AnimatorCullingMode.AlwaysAnimate;dancer.Rebind();dancer.Update(0);
                    var body=new Body(a,dancer);int beat=0;
                    foreach(float t in frames)
                    {
                        BakeAnubisWake.PoseAt(dancer,i,score,beats,ref beat,t);
                        body.Pose(t,i);body.Record(t);
                    }
                    var clip=body.Save(i==0?"Duet - passage to the ferry":"Duet - answering palms");
                    // Restore the untouched prefab pose before serializing the clip reference.
                    var original=AssetDatabase.LoadAssetAtPath<GameObject>(Pair).transform.Find(root.name);
                    foreach(var tr in root.GetComponentsInChildren<Transform>(true))
                    {
                        var reference=original.Find(AnimationUtility.CalculateTransformPath(tr,root));
                        if(tr!=root && reference){tr.localPosition=reference.localPosition;tr.localRotation=reference.localRotation;}
                    }
                    StageDancer(root,i,0,Vector3.zero,Quaternion.identity);
                    // Keep the clips with the existing dance controller as unconnected
                    // states. Only the song-clock sample takes ownership of the skeleton.
                    var controller=(AnimatorController)a.runtimeAnimatorController;
                    var machine=controller.layers[0].stateMachine;
                    var state=machine.states.Select(s=>s.state).FirstOrDefault(s=>s.name==clip.name);
                    if(!state)state=machine.AddState(clip.name);
                    state.motion=clip;
                    EditorUtility.SetDirty(controller);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(root);
                }
                finally{UnityEngine.Object.DestroyImmediate(sample);}
            }
            BindScoredArmatures(group.transform);
            BuildMarks(group.transform);
            group.SetActive(false);
            PrefabUtility.SaveAsPrefabAsset(group,Pair);AssetDatabase.SaveAssets();
        }
        finally{PrefabUtility.UnloadPrefabContents(group);}
        BakeAnubisWake.Bake();
    }

    static void BuildMarks(Transform group)
    {
        for(int i=0;i<3;i++)
        {
            string name=i==0?"Upper palm":i==1?"Lower palm":"Ferry reflection";
            var node=group.Find(name);
            if(!node){node=new GameObject(name).transform;node.SetParent(group,false);}
            var mf=node.GetComponent<MeshFilter>();if(!mf)mf=node.gameObject.AddComponent<MeshFilter>();
            var mr=node.GetComponent<MeshRenderer>();if(!mr)mr=node.gameObject.AddComponent<MeshRenderer>();
            // One small billboard per palm. The river-coloured reflection lies flat below the hull.
            mf.sharedMesh=Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            string shader=i<2?"Palm glint":"Ferry reflection";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(Art+shader+".mat");
            if(!mat){mat=new Material(Shader.Find("Pyramid/"+shader));AssetDatabase.CreateAsset(mat,Art+shader+".mat");}
            mr.sharedMaterial=mat;mr.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;mr.receiveShadows=false;
            if(i<2)node.localPosition=PalmPoint(i==0);
            else node.localScale=new Vector3(5.9f,13f,1f);
            node.gameObject.SetActive(false);
        }
    }
}
