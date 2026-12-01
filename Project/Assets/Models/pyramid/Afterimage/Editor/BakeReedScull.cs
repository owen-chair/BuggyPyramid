using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using static AfterimageCrossing;

public static partial class BakeAnubisDuet
{
    const string Gather = "Ferry - gather the reeds", Stroke = "Ferry - push scull", Brace = "Ferry - brace the catch";

    sealed partial class Body
    {
        static Quaternion Palm(int side)
        {
            Vector3 normal = (side==0 ? new Vector3(-.22f,-.89f,-.27f) : new Vector3(.27f,-.92f,-.21f)).normalized;
            Vector3 knuckles = Vector3.ProjectOnPlane(side==0 ? Vector3.left : Vector3.right,normal).normalized;
            return Quaternion.LookRotation(Vector3.forward,Vector3.down)*Quaternion.Inverse(Quaternion.LookRotation(knuckles,normal));
        }
        static Vector3 Pad(int side) => (side==0 ? new Vector3(-.071f,-.012f,-.003f) : new Vector3(.059f,-.010f,-.009f))*Scale;

        internal void Attach(int side, Mesh oar, Mesh sparks, Material metal, Material light)
        {
            string name=(side==0 ? "Left" : "Right")+"Hand";
            Transform hand=bones[name];
            var shaft=ReedMesh.Draw(hand,"Lotus oar",oar,metal);
            // Author at the measured pad in bind space. The child then follows every wrist sample.
            shaft.position=hand.position+Rig(Pad(side));
            shaft.rotation=root.rotation*Quaternion.Inverse(Palm(side))*Quaternion.LookRotation(side==0?Vector3.left:Vector3.right,Up);
            shaft.localScale=Vector3.one/hand.lossyScale.x;
            ReedMesh.Draw(shaft,"Gathering sparks",sparks,light);
            shaft.gameObject.SetActive(false);
        }
        internal void GatherOars(float gather)
        {
            Pose(DuetEnd,0);
            float arms=E(gather,0,.48f), opening=Mathf.Sin(Mathf.PI*gather);
            float torso = -11f+6f*opening;
            Orient("Spine",Quaternion.Euler(Mathf.Lerp(8,torso,arms),0,0));
            Orient("Chest",Quaternion.Euler(Mathf.Lerp(13,torso+3,arms),0,0));
            Orient("Neck",Quaternion.Euler(-4+arms*(5+9*opening),0,0));
            Orient("Head",Quaternion.Euler(1+arms*(1+14*opening),0,0));
            for(int k=0;k<2;k++)
            {
                int sign=k==0?-1:1;string n=k==0?"Left":"Right", h=n+"Hand";
                float yaw=33+11*opening;
                float dip=17.5f-9*opening;
                Vector3 shaft=Quaternion.AngleAxis(-sign*yaw,Up)*Quaternion.AngleAxis(-sign*dip,Vector3.forward)*(sign*Vector3.right);
                Quaternion axis=Quaternion.LookRotation(shaft,Up)*Quaternion.AngleAxis(sign*5,Vector3.forward);
                Quaternion press=axis*Quaternion.Inverse(Quaternion.LookRotation(sign*Vector3.right,Up))*Palm(k);
                Vector3 grip=new Vector3(sign*(.37f+.045f*opening),1.137f+.10f*opening,.035f);
                Quaternion shoulder=bones[n+"Shoulder"].localRotation;
                Orient(n+"Shoulder",Quaternion.Euler(6,sign*-12,-sign*6));
                bones[n+"Shoulder"].localRotation=Quaternion.Slerp(shoulder,bones[n+"Shoulder"].localRotation,arms);
                var upper=bones[n+"UpperArm"];var lower=bones[n+"LowerArm"];
                var a=upper.localRotation;var b=lower.localRotation;var hand=bones[h];var old=hand.localRotation;
                Limb(n+"UpperArm",n+"LowerArm",h,World(grip-press*Pad(k)),Rig(new Vector3(sign*.62f,-.42f,-.90f)),true);
                hand.rotation=root.rotation*press*rest[h];
                var goal=hand.localRotation;
                upper.localRotation=Quaternion.Slerp(a,upper.localRotation,arms);
                lower.localRotation=Quaternion.Slerp(b,lower.localRotation,arms);
                hand.localRotation=Quaternion.Slerp(old,goal,arms);
            }
        }
        // The foot soles and pelvis remain registered to the bench and curved planking.
        // Work in actor metres, then bake native joint rotations for the rider's existing rig.
        internal void DriveOars(float phase,float brace)
        {
            GatherOars(1);
            var ready=joints.Select(j=>j.localRotation).ToArray();
            var hip=bones["Hips"];
            var readyHip=hip.localPosition;
            var feet=new[]{bones["LeftFoot"],bones["RightFoot"]};
            var heels=feet.Select(f=>f.position).ToArray();
            var soles=feet.Select(f=>f.rotation).ToArray();

            float travel=ScullTravel(phase);
            float unweight=E(phase,.218f,.36f)*(1-E(phase,.81f,.97f));
            float recoil=E(phase,.179f,.245f)*(1-E(phase,.245f,.385f));
            float headDrag=E(phase,.035f,.24f)*(1-E(phase,.42f,.89f));
            hip.position+=Rig(new Vector3(0,-.012f+.010f*travel,-.015f+.032f*travel));
            Orient("Hips",Quaternion.Euler(-13+25*travel,0,0));
            Orient("Spine",Quaternion.Euler(-38+83*travel+5*recoil,0,0));
            Orient("Chest",Quaternion.Euler(-43+94*travel+8*recoil,0,0));
            Orient("Neck",Quaternion.Euler(-19+50*headDrag+8*recoil,0,0));
            Orient("Head",Quaternion.Euler(-9+37*headDrag+5*recoil,0,0));
            // The inside end and the blade exchange fore/aft travel about the same side pin.
            // Interpolate sin(sweep) so the blade's longitudinal velocity tracks DriveForce.
            float sweep=Mathf.Asin(Mathf.Lerp(.75f,-.82f,travel));
            float dip=(23+3*DriveForce(phase)-21*unweight)*Mathf.Deg2Rad;
            float outward=Mathf.Cos(sweep);
            for(int k=0;k<2;k++)
            {
                int sign=k==0?-1:1;string n=k==0?"Left":"Right";
                Limb(n+"UpperLeg",n+"LowerLeg",n+"Foot",heels[k],Rig(new Vector3(sign*(.18f+.09f*travel),0,1)),false);
                feet[k].rotation=soles[k];
                Vector3 shaft=new Vector3(sign*outward*Mathf.Cos(dip),-Mathf.Sin(dip),Mathf.Sin(sweep)*Mathf.Cos(dip));
                Quaternion frame=Quaternion.LookRotation(shaft,Up)*Quaternion.AngleAxis(sign*(4+74*unweight),Vector3.forward);
                Quaternion press=frame*Quaternion.Inverse(Quaternion.LookRotation(sign*Vector3.right,Up))*Palm(k);
                Vector3 pin=new Vector3(sign*.78f,.97f+.060f*unweight,.17f);
                Vector3 grip=pin-shaft*.50f;
                Orient(n+"Shoulder",Quaternion.Euler(-25+65*travel,sign*(-30+62*travel),sign*(8-18*travel)));
                Limb(n+"UpperArm",n+"LowerArm",n+"Hand",World(grip-press*Pad(k)),
                    Rig(new Vector3(sign*(.72f+.19f*(1-travel)),-.38f,-.84f)),true);
                bones[n+"Hand"].rotation=root.rotation*press*rest[n+"Hand"];
            }
            float weight=E(brace,0,1);
            for(int j=0;j<joints.Length;j++)joints[j].localRotation=Quaternion.Slerp(ready[j],joints[j].localRotation,weight);
            hip.localPosition=Vector3.Lerp(readyHip,hip.localPosition,weight);
        }
    }

    [MenuItem("Tools/Afterimage/Bake oar choreography and river approach")]
    public static void BakeSculling()
    {
        var ride=Object.FindObjectOfType<AfterimageCrossing>(true);
        if(!ride)throw new System.InvalidOperationException("Open the Afterimage ride scene before baking.");
        var pair=PrefabUtility.LoadPrefabContents(Pair);
        try
        {
            pair.SetActive(true);
            Transform left=pair.transform.Find("Anubis left");
            var control=(AnimatorController)left.GetComponent<Animator>().runtimeAnimatorController;
            var machine=control.layers[0].stateMachine;
            var temp=Object.Instantiate(left.gameObject);
            var model=temp.GetComponent<Animator>();
            try
            {
                model.cullingMode=AnimatorCullingMode.AlwaysAnimate;model.Rebind();model.Update(0);
                for(int i=0;i<3;i++)
                {
                    var body=new Body(model,model);
                    int frames=i==0 ? 60 : 120;
                    for(int f=0;f<=frames;f++)
                    {
                        float u=f/(float)frames;
                        if(i==0)body.GatherOars(u);
                        else body.DriveOars(i==1?u:0,i==1?1:u);
                        body.Record(DuetStart+u);
                    }
                    var clip=body.Save(i==0?Gather:i==1?Stroke:Brace);
                    var state=machine.states.Select(s=>s.state).FirstOrDefault(s=>s.name==clip.name);
                    if(!state)state=machine.AddState(clip.name);
                    state.motion=clip;
                }
                BuildDeparture(model,control,pair.transform);
                EditorUtility.SetDirty(control);
                var actual=new Body(left.GetComponent<Animator>(),model);
                ReedMesh.Build(pair.transform,actual);
                // Body reads the bind skeleton. Restore the original prefab transforms after socket calibration.
                var original=AssetDatabase.LoadAssetAtPath<GameObject>(Pair).transform.Find(left.name);
                foreach(Transform bone in left.GetComponentsInChildren<Transform>(true))
                {
                    if(bone==left || bone.name=="Lotus oar" || bone.name=="Gathering sparks")continue;
                    var other=original.Find(AnimationUtility.CalculateTransformPath(bone,left));
                    if(other){bone.localPosition=other.localPosition;bone.localRotation=other.localRotation;}
                }
            }
            finally{Object.DestroyImmediate(temp);}
            BakeRiverApproach(ride,pair.transform);
            pair.SetActive(false);
            PrefabUtility.SaveAsPrefabAsset(pair,Pair);AssetDatabase.SaveAssets();
        }
        finally{PrefabUtility.UnloadPrefabContents(pair);}
        BakeAnubisWake.Bake();
    }
}
