using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using static AfterimageCrossing;

public static partial class BakeAnubisDuet
{
    sealed partial class Body
    {
        readonly Quaternion[] incoming=new Quaternion[(int)HumanBodyBones.LastBone];
        Vector3 ArrivalCentre(float t,float side,float speed)
        {
            return new Vector3(BrakeSide(t,side),0,BrakeTravel(t,speed))/DuetScale;
        }
        static Quaternion Turn(float t){return Quaternion.Euler(0,TurnToDoor(t),0);}
        internal void EndingPose(float t,float side,float speed,float distance,int front)
        {
            RunPose(distance+BrakeTravel(t,speed),0,false);
            if(t<=.045f)return;
            Vector3 incomingHip=bones["Hips"].localPosition;
            for(int j=0;j<joints.Length;j++)incoming[j]=joints[j].localRotation;
            root.localPosition=ArrivalCentre(t,side,speed);
            root.localRotation=Turn(t);
            float compress=E(t,.06f,.32f)*(1-E(t,.37f,.88f));
            float open=E(t,.57f,1.49f),quiet=E(t,1.04f,ArrivalSettle);
            float swing=E(t,.10f,.48f)*(1-E(t,.48f,1.04f));
            float counter=front==0?-1:1;
            bones["Hips"].position=World(new Vector3(counter*.082f*compress,.916f-.212f*compress-.055f*(1-open),.025f-.063f*compress));
            Orient("Hips",Quaternion.Euler(6*compress,-9*swing,-counter*5.4f*compress));
            Orient("Spine",Quaternion.Euler(14*(1-open)-24*compress,-15*swing,-counter*5*compress));
            Orient("Chest",Quaternion.Euler(11*(1-open)-22*compress,-22*swing,-counter*6*compress));
            Orient("Neck",Quaternion.Euler(-3-7*open,-23*swing,0));
            Orient("Head",Quaternion.Euler(-4-5.5f*quiet,-24*swing,0));
            for(int k=0;k<2;k++){
                string n=k==0?"Left":"Right";
                float sign=k==0?-1f:1f;
                bool brace=k==front;
                float heel=brace?.19f:.41f, lift=brace?.48f:.86f, land=brace?.86f:1.14f;
                float yaw=TurnToDoor(heel)+sign*6;
                Vector3 first=ArrivalCentre(heel+.073f,side,speed)+Quaternion.Euler(0,yaw,0)*new Vector3(sign*.155f,.0025f,brace?.22f:.07f);
                Vector3 last=ArrivalCentre(ArrivalSettle,side,speed)+Turn(ArrivalSettle)*new Vector3(sign*.173f,.0025f,.095f);
                float step=E(t,lift,land);
                Vector3 ball=Vector3.Lerp(first,last,step)+Up*(.135f*Mathf.Sin(Mathf.PI*step));
                float pick=E(t,.075f,heel);
                Vector3 original=World(footGoals[k]);
                ball=Vector3.Lerp(original,ball,pick)+Up*(.073f*Mathf.Sin(Mathf.PI*pick));
                float roll=Mathf.Lerp(brace?-7:7,0,E(t,heel-.06f,heel+.10f))+16*Mathf.Sin(Mathf.PI*step);
                Quaternion worldSole=Quaternion.Euler(0,Mathf.LerpAngle(yaw,-180+sign*7,step),0)*Quaternion.Euler(roll,0,0);
                Vector3 restBall=points[n+"Toes"]-points[n+"Foot"];
                restBall.y-=points[n+"Toes"].y;
                Limb(n+"UpperLeg",n+"LowerLeg",n+"Foot",ball-worldSole*restBall,Rig(new Vector3(sign*.12f,.07f,1)),false);
                Orient(n+"Foot",Quaternion.Inverse(root.rotation)*worldSole);
                Orient(n+"Toes",Quaternion.Inverse(root.rotation)*worldSole*Quaternion.Euler(-roll*.54f,0,0));
                footGoals[k]=Quaternion.Inverse(root.rotation)*(ball-root.position);
                plantWeight[k]=pick;

                Orient(n+"Shoulder",Quaternion.Euler(-2*open,sign*8*compress,sign*(4.0f*open-5*compress)));
                var upper=bones[n+"UpperArm"];
                Vector3 wing=new Vector3(sign,.385f,.088f).normalized;
                float reach=(points[n+"LowerArm"]-points[n+"UpperArm"]).magnitude+(points[n+"Hand"]-points[n+"LowerArm"]).magnitude;
                Vector3 goal=upper.position+Rig(wing)*(.991f*reach);
                Vector3 sweep=World(new Vector3(sign*(.38f+.14f*swing),1.12f+.12f*(brace?1:-1)*swing,.19f+(brace?-.30f:.21f)*swing));
                Limb(n+"UpperArm",n+"LowerArm",n+"Hand",Mix(sweep,goal,open),Rig(new Vector3(sign*.25f,-.90f,-.50f)),true);
                Vector3 palm=(k==0?new Vector3(-.22f,-.89f,-.27f):new Vector3(.27f,-.92f,-.21f)).normalized;
                Quaternion bind=Quaternion.Inverse(Quaternion.LookRotation(Vector3.ProjectOnPlane(sign*Vector3.right,palm),palm));
                Vector3 fingers=Vector3.Slerp(new Vector3(sign*.48f,.14f,.86f),new Vector3(sign,.38f,.07f),open);
                Vector3 presentation=Vector3.Slerp(new Vector3(sign*.4f,-.3f,.8f),new Vector3(-sign*.15f,.44f,.90f),open);
                Orient(n+"Hand",Quaternion.LookRotation(fingers,presentation)*bind);
            }
            PlantSoles();
            float blend=E(t,.045f,.24f);
            for(int j=0;j<joints.Length;j++)joints[j].localRotation=Quaternion.Slerp(incoming[j],joints[j].localRotation,blend);
            bones["Hips"].localPosition=Vector3.Lerp(incomingHip,bones["Hips"].localPosition,blend);
        }
        readonly Quaternion[] joinRotation=new Quaternion[(int)HumanBodyBones.LastBone];
        Vector3 joinHip;
        internal void RememberJoin(float distance)
        {
            RunPose(distance,0,false);
            for(int j=0;j<joints.Length;j++){
                joinRotation[j]=source[j].localRotation*Quaternion.Inverse(joints[j].localRotation);
                if(joints[j].name=="Hips")joinHip=source[j].localPosition-joints[j].localPosition;
            }
        }
        internal void FinishPlant(float t)
        {
            if(t<.085f){
                float w=1-E(t,0,.085f);
                for(int j=0;j<joints.Length;j++)
                    joints[j].localRotation=Quaternion.Slerp(Quaternion.identity,joinRotation[j],w)*joints[j].localRotation;
                bones["Hips"].localPosition+=w*joinHip;
            }
            if(t<=0 || t>.5f)return;
            // Joint-space blends can place the edge of a rolling heel below the stone
            // even with a valid ankle target. Resolve against the posed sole after blending.
            footSkin.BakeMesh(soleSample);soleSample.GetVertices(skinPoints);
            for(int k=0;k<2;k++){
                float low=float.PositiveInfinity;
                foreach(int i in soles[k])low=Mathf.Min(low,footSkin.transform.TransformPoint(skinPoints[i]).y);
                if(low>=.002f)continue;
                string side=k==0?"Left":"Right";var foot=bones[side+"Foot"];var toe=bones[side+"Toes"];
                var sole=foot.rotation;var digits=toe.rotation;
                Limb(side+"UpperLeg",side+"LowerLeg",side+"Foot",foot.position+Up*((.002f-low)*E(t,0,.027f)),
                    Rig(new Vector3(k==0?-.10f:.10f,.07f,1)),false);
                foot.rotation=sole;toe.rotation=digits;
            }
        }
        internal int BrakingFoot(float d)
        {
            RunPose(d,0,false);
            return bones["LeftFoot"].position.y<bones["RightFoot"].position.y?0:1;
        }
        internal Vector3 JointPoint(string name){return root.InverseTransformPoint(bones[name].position)*Scale;}
        internal Mesh PosedSurface()
        {
            var sk=root.GetComponentInChildren<SkinnedMeshRenderer>();var m=new Mesh();sk.BakeMesh(m);
            var v=m.vertices;for(int i=0;i<v.Length;i++)v[i]=root.InverseTransformPoint(sk.transform.TransformPoint(v[i]))*Scale;
            m.vertices=v;return m;
        }
    }

    static void EndingOffer(AfterimageCrossing ride,Transform pair,float eye,Animator a,Animator dance)
    {
        var fingers=new Body(a,dance);
        var stride=AssetDatabase.LoadAssetAtPath<AnimationClip>(Art+"Eye - running stride.anim");
        var sourceRig=dance.transform.Find("Anubis rig").gameObject;
        Vector3 end=ride.route.Last(),forward=ride.tangents.Last().normalized;
        var mark=Child(pair,"One thread of blue");
        Vector3 p=end+forward*FinalRunout;
        Physics.SyncTransforms();
        // The authored stone floor carries the empty station a few millimetres below route height.
        var floor=Physics.RaycastAll(ride.transform.TransformPoint(p+Up),Vector3.down,2f,~0,QueryTriggerInteraction.Ignore)
            .Where(h=>Vector3.Dot(h.normal,Up)>.95f).OrderBy(h=>Mathf.Abs(h.distance-1)).First();
        p.y=ride.transform.InverseTransformPoint(floor.point).y+.002f;
        mark.localPosition=p;mark.localRotation=Quaternion.LookRotation(-forward);mark.localScale=Vector3.one;
        for(int lane=0;lane<ride.floatStations.Length;lane++){
            float[] arc=ride.SprintArc(lane,eye);
            Vector4 timing=ride.SprintMeasure(lane,eye,ride.score.clip.length,arc.Last());
            float speed=3*timing.y,side=ride.RunSide(lane);
            int foot=fingers.BrakingFoot(timing.z+BrakeTravel(.19f,speed));
            stride.SampleAnimation(sourceRig,timing.z/StrideScale);
            fingers.RememberJoin(timing.z);
            const int frames=168;
            for(int i=0;i<=frames;i++){
                float t=ArrivalSettle*i/frames;
                fingers.EndingPose(t,side,speed,timing.z,foot);
                fingers.FinishPlant(t);
                fingers.Record(DuetStart+ArrivalClipSlot*lane+t);
            }
        }
        KeepStride((AnimatorController)dance.runtimeAnimatorController,fingers.Save("Room - offer the last thread"));
        var skin=fingers.PosedSurface();
        try{new LastThreads(fingers,skin).Build(mark);}
        finally{Object.DestroyImmediate(skin);fingers.ReleaseSoles();}
        mark.gameObject.SetActive(false);
    }
    sealed class LastThreads
    {
        readonly Body body;
        readonly Vector3[] surface;
        readonly int[] triangles;
        readonly List<Vector3> vertices=new List<Vector3>();
        readonly List<Vector4> uv=new List<Vector4>(), open=new List<Vector4>(), nextRoot=new List<Vector4>(), nextOpen=new List<Vector4>(), spool=new List<Vector4>();
        readonly List<int> indices=new List<int>();
        int count;
        internal LastThreads(Body body,Mesh mesh){this.body=body;surface=mesh.vertices;triangles=mesh.triangles;}
        static Vector3 P(float x,float y,float z){return new Vector3(x,y,z);}
        Vector3 Joint(string name){return body.JointPoint(name);}
        static Vector3 Curve(Vector3[] pts,float u)
        {
            float x=Mathf.Clamp01(u)*(pts.Length-1);int i=Mathf.Min((int)x,pts.Length-2);
            float f=x-i;Vector3 a=pts[i],b=pts[i+1],da=.5f*(b-pts[Mathf.Max(i-1,0)]),db=.5f*(pts[Mathf.Min(i+2,pts.Length-1)]-a);
            return Vector3.LerpUnclamped(a,b,f*f*(3-2*f))+f*(1-f)*((1-f)*da-f*db);
        }

        // Wind along the actual posed triangles, including the headdress and skirt.
        // Choose the outward intersection nearest the expected girth where shells overlap.
        Vector3 OnSkin(Vector3 centre,Vector3 ray,float radius)
        {
            float nearest=float.PositiveInfinity,range=radius;
            for(int i=0;i<triangles.Length;i+=3){
                Vector3 a=surface[triangles[i]],b=surface[triangles[i+1]]-a,c=surface[triangles[i+2]]-a,h=Vector3.Cross(ray,c);
                float det=Vector3.Dot(b,h);if(Mathf.Abs(det)<1e-9f)continue;
                Vector3 t=centre-a;float s=Vector3.Dot(t,h)/det;if(s<0 || s>1)continue;
                Vector3 q=Vector3.Cross(t,b);float v=Vector3.Dot(ray,q)/det;if(v<0 || s+v>1)continue;
                float hit=Vector3.Dot(c,q)/det,err=Mathf.Abs(hit-radius);
                if(hit>=0 && hit<radius+.18f && err<nearest){range=hit;nearest=err;}
            }
            if(float.IsPositiveInfinity(nearest)){
                Vector3 aim=centre+ray*radius,closest=aim;
                for(int i=0;i<surface.Length;i++){
                    float d=(surface[i]-aim).sqrMagnitude;if(d<nearest){nearest=d;closest=surface[i];}
                }
                return closest+.003f*ray;
            }
            return centre+ray*(range+.003f);
        }
        void Bundle(Vector3[] spine,Vector3[] shape,int strands,float turns,float girth,float breadth,float seed,bool linger=false)
        {
            const int spans=84;
            for(int strand=0;strand<strands;strand++){
                float variant=strand==0?0:strand%2==1?(strand+1)*.5f:-strand*.5f;
                float salt=Mathf.Repeat(seed+.3137f*strand,1f);
                var rest=new Vector3[spans+1];var flight=new Vector3[spans+1];var spineAt=new Vector3[spans+1];
                for(int i=0;i<=spans;i++){
                    float u=(float)i/spans;var axis=(Curve(spine,u+.012f)-Curve(spine,u-.012f)).normalized;
                    Vector3 front=Vector3.ProjectOnPlane(Vector3.forward,axis).normalized;
                    Vector3 cross=Vector3.Cross(axis,front);
                    float angle=2*Mathf.PI*(turns*u+seed+.31f*strand);
                    Vector3 normal=front*Mathf.Cos(angle)+cross*Mathf.Sin(angle);
                    spineAt[i]=Curve(spine,u);rest[i]=OnSkin(spineAt[i],normal,girth*(.84f+.16f*Mathf.Sin(Mathf.PI*u)));
                    float sweep=4.6f*u+seed*5.7f,splay=variant*(.037f+.056f*Mathf.Sin(Mathf.PI*u));
                    flight[i]=Curve(shape,u)+splay*P(Mathf.Sin(sweep*1.4f),.74f*Mathf.Cos(sweep),1.6f*Mathf.Sin(sweep+1));
                }
                // The centreline stays anchored to the sculpture. Once it lifts, use the
                // continuous winding axis to pace the larger curl over engraved edges.
                int start=vertices.Count;float width=breadth*(strand==0?1:.45f+.07f*Mathf.Abs(variant));
                float life=linger?LastThreadLife:Mathf.Lerp(2.88f,4.15f,salt);
                for(int i=0;i<=spans;i++){
                    float u=(float)i/spans;int prev=Mathf.Max(0,i-1),next=Mathf.Min(spans,i+1);
                    float inv=1f/(next-prev);
                    Vector3 alongRest=rest[i]+(rest[next]-rest[prev])*inv;
                    Vector3 alongFree=flight[i]+(flight[next]-flight[prev])*inv;
                    Vector3 alongSpool=spineAt[i]+(spineAt[next]-spineAt[prev])*inv;
                    for(int k=0;k<2;k++){
                        vertices.Add(rest[i]);uv.Add(new Vector4(u,2*k-1,salt,width));
                        open.Add(new Vector4(flight[i].x,flight[i].y,flight[i].z,life));
                        nextRoot.Add(alongRest);
                        nextOpen.Add(alongFree);spool.Add(new Vector4(spineAt[i].x,spineAt[i].y,alongSpool.x,alongSpool.y));
                    }
                    if(i<spans){int k=start+i*2;indices.AddRange(new[]{k,k+1,k+2,k+1,k+3,k+2});}
                }
                count++;
            }
        }
        internal void Build(Transform mark)
        {
            Vector3 heart=Joint("Chest"),hips=Joint("Hips"),head=Joint("Head");
            for(int k=0;k<2;k++){
                int s=k==0?-1:1;string n=k==0?"Left":"Right";float az=k==0?.26f:-.18f;
                Vector3 hand=Joint(n+"Hand"),elbow=Joint(n+"LowerArm"),arm=Joint(n+"UpperArm");
                Vector3 tip=hand+P(s*.115f,.045f,.016f),ear=head+P(s*.083f,.305f,-.072f);
                // Different arcs on the two sides keep the opening legible through the
                // centre. This passage measures 9.32 m across with a 4.917 m ceiling.
                var shoulderCurl=k==0?new[]{P(-.21f,1.43f,.13f),P(-.72f,1.54f,.40f),P(-1.39f,1.75f,.34f),P(-2.03f,1.91f,-.12f),
                    P(-2.10f,2.24f,-.41f),P(-1.78f,2.46f,-.49f),P(-1.27f,2.36f,-.11f),P(-1.19f,2.15f,.28f)}:
                    new[]{P(.22f,1.43f,.19f),P(.88f,1.60f,.31f),P(1.62f,1.90f,-.20f),P(1.92f,2.29f,-.47f),P(1.72f,2.47f,-.37f),
                    P(1.24f,2.45f,-.08f),P(.99f,2.22f,.24f),P(1.13f,2.01f,.39f),P(1.40f,2.03f,.36f)};
                Bundle(new[]{arm,elbow,hand,tip},shoulderCurl,3,1.92f,.077f,.085f,.15f+.36f*k);
                var fingerCurl=k==0?new[]{P(-.48f,1.52f,.12f),P(-1.05f,1.76f,.34f),P(-1.69f,1.56f,.55f),P(-2.17f,1.25f,-.11f),
                    P(-2.11f,.96f,-.45f),P(-1.64f,.93f,-.18f),P(-1.45f,1.07f,.18f)}:
                    new[]{P(.53f,1.54f,.06f),P(1.24f,1.68f,.24f),P(1.83f,1.62f,.04f),P(2.18f,1.83f,-.25f),P(2.22f,2.05f,-.43f)};
                Bundle(new[]{elbow,hand,tip},fingerCurl,2,1.26f,.052f,.046f,.31f+.42f*k);
                Bundle(new[]{heart,Joint("Neck"),head,ear},new[]{P(s*.05f,1.40f,.19f),P(s*.34f,1.64f,.10f),P(s*.42f,1.98f,-.24f),
                    P(s*.20f,2.23f,-.36f),P(s*.28f,2.40f+.18f*az,.05f),P(s*(k==0?.92f:.65f),2.49f+.18f*az,.30f)},2,2.12f,.114f,.041f,.64f+.26f*k);
                var lower=k==0?new[]{P(-1.60f,.10f,.25f),P(-1.14f,.26f,.20f),P(-.81f,.58f,-.33f),P(-.37f,.75f,-.56f),
                    P(.06f,.98f,-.04f),P(.13f,1.31f,.45f),P(-.15f,1.46f,.52f)}:
                    new[]{P(.54f,.12f,.48f),P(.88f,.29f,.14f),P(.75f,.61f,-.34f),P(.27f,.79f,-.56f),
                    P(-.11f,1.06f,-.04f),P(.05f,1.39f,.40f),P(.64f,1.49f,.67f)};
                Bundle(new[]{Joint(n+"Toes"),Joint(n+"Foot"),Joint(n+"LowerLeg"),Joint(n+"UpperLeg"),hips},lower,3,2.74f,.107f,.058f,.46f+.35f*k);
                var chest=k==0?new[]{P(-.53f,.72f,.22f),P(-.76f,1.04f,-.27f),P(-.51f,1.43f,-.52f),P(.07f,1.54f,-.33f),P(.55f,1.31f,.19f),
                    P(.46f,1.07f,.55f),P(.07f,1.06f,.49f),P(-.08f,1.31f,.21f),P(.11f,1.65f,-.14f)}:
                    new[]{P(.35f,.59f,-.04f),P(.58f,.79f,-.32f),P(.47f,1.13f,-.50f),P(-.09f,1.28f,-.14f),
                    P(-.51f,1.52f,.27f),P(-.44f,1.83f,.47f),P(-.03f,2.02f,.33f)};
                Bundle(new[]{hips+P(s*.09f,-.22f,0),hips,Joint("Spine"),heart,arm},chest,2,3.10f,.163f,.065f,.05f+.67f*k);
            }
            // This single long S takes the colour from the sternum and floats in the empty doorway.
            Bundle(new[]{Joint("LeftFoot"),Joint("LeftLowerLeg"),hips,Joint("Spine"),heart,Joint("RightUpperArm"),Joint("RightLowerArm"),Joint("RightHand")},
                new[]{P(1.95f,.16f,.26f),P(1.38f,.29f,.48f),P(.85f,.55f,.19f),P(.57f,1.06f,-.24f),P(.15f,1.40f,-.38f),
                    P(-.52f,1.56f,-.17f),P(-1.16f,1.77f,.18f),P(-1.48f,2.13f,.37f),P(-1.39f,2.42f,.08f),P(-1.08f,2.49f,-.20f),P(-.91f,2.38f,-.32f)},1,4.1f,.103f,.072f,.29f,true);
            string path=Art+"Last thread paths.asset";var m=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!m){m=new Mesh{name="Last thread paths"};AssetDatabase.CreateAsset(m,path);}
            m.Clear();m.SetVertices(vertices);m.SetUVs(0,uv);m.SetUVs(1,open);m.SetUVs(2,nextRoot);m.SetUVs(3,nextOpen);m.SetUVs(4,spool);m.SetTriangles(indices,0);
            var bounds=new Bounds(vertices[0],Vector3.zero);foreach(var pt in open)bounds.Encapsulate((Vector3)pt);
            foreach(var pt in vertices)bounds.Encapsulate(pt);bounds.Expand(new Vector3(.85f,.88f,.92f));m.bounds=bounds;EditorUtility.SetDirty(m);
            path=Art+"Last thread.mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!mat){mat=new Material(Shader.Find("Pyramid/One thread of blue")){name="Last thread"};AssetDatabase.CreateAsset(mat,path);}
            var mf=mark.GetComponent<MeshFilter>();if(!mf)mf=mark.gameObject.AddComponent<MeshFilter>();mf.sharedMesh=m;
            var mr=mark.GetComponent<MeshRenderer>();if(!mr)mr=mark.gameObject.AddComponent<MeshRenderer>();mr.sharedMaterial=mat;
            mr.shadowCastingMode=ShadowCastingMode.Off;mr.receiveShadows=false;mr.lightProbeUsage=LightProbeUsage.Off;mr.reflectionProbeUsage=ReflectionProbeUsage.Off;
            Debug.Log($"Last offering: {count} wound strands, {m.vertexCount} vertices, mark {mark.localPosition:F3}, floor at {mark.localPosition.y:F3}, bounds {m.bounds}.");
        }
    }
}

