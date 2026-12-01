using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using static AfterimageCrossing;

public static partial class BakeAnubisDuet
{
    sealed partial class Body
    {
        internal void FeatherOars(float time)
        {
            GatherOars(1);
            float sweep=E(time,.06f,.87f), settle=Mathf.Sin(Mathf.PI*time);
            Orient("Spine",Quaternion.Euler(8f+11f*sweep+3f*settle,0,0));
            Orient("Chest",Quaternion.Euler(13f+10f*sweep,0,0));
            Orient("Neck",Quaternion.Euler(3f-6f*sweep,0,0));
            Orient("Head",Quaternion.Euler(3f-8f*sweep,0,0));
            for(int k=0;k<2;k++)
            {
                int side=k==0?-1:1; string arm=k==0?"Left":"Right";
                // The leaf travels outboard around the gunwale before feathering beside the stern.
                float yaw=Mathf.Lerp(-12,-74,sweep)*Mathf.Deg2Rad;
                Vector3 shaft=new Vector3(side*Mathf.Cos(yaw),.13f+.12f*settle,Mathf.Sin(yaw)).normalized;
                Quaternion axis=Quaternion.LookRotation(shaft,Up)*Quaternion.AngleAxis(side*(67+15*sweep),Vector3.forward);
                Quaternion hand=axis*Quaternion.Inverse(Quaternion.LookRotation(side*Vector3.right,Up))*Palm(k);
                Vector3 grip=new Vector3(side*(.43f+.075f*settle),1.08f+.065f*settle,.22f+.15f*sweep);
                Orient(arm+"Shoulder",Quaternion.Euler(11+9*sweep,side*(-12+21*sweep),-side*8));
                Limb(arm+"UpperArm",arm+"LowerArm",arm+"Hand",World(grip-hand*Pad(k)),
                    Rig(new Vector3(side*.76f,-.38f,-.68f)),true);
                bones[arm+"Hand"].rotation=root.rotation*hand*rest[arm+"Hand"];
            }
        }
    }

    static void BuildDeparture(Animator model,AnimatorController controller,Transform pair)
    {
        var body=new Body(model,model);
        for(int i=0;i<=60;i++){float u=i/60f;body.FeatherOars(u);body.Record(DuetStart+u);}
        var clip=body.Save("Ferry - fold the oars");
        var machine=controller.layers[0].stateMachine;
        var state=machine.states.Select(s=>s.state).FirstOrDefault(s=>s.name==clip.name);
        if(!state)state=machine.AddState(clip.name);
        state.motion=clip;EditorUtility.SetDirty(controller);

        // UV.x is age along the recent stern path, UV.y circles its section.
        const int rows=40, sides=12;
        var uv=new Vector2[(rows+1)*(sides+1)];
        var vertices=new Vector3[uv.Length];
        var triangles=new int[rows*sides*6];
        for(int i=0;i<=rows;i++)for(int j=0;j<=sides;j++)
        {
            int a=i*(sides+1)+j;
            uv[a]=new Vector2(i/(float)rows,j/(float)sides);
            vertices[a]=new Vector3(uv[a].y,0,-uv[a].x);
            if(i==rows||j==sides)continue;
            int n=(i*sides+j)*6,b=a+sides+1;
            triangles[n]=a;triangles[n+1]=b;triangles[n+2]=a+1;
            triangles[n+3]=a+1;triangles[n+4]=b;triangles[n+5]=b+1;
        }
        string path=Art+"Flight wake.asset";var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(!mesh){mesh=new Mesh{name="Flight wake"};AssetDatabase.CreateAsset(mesh,path);}
        mesh.Clear();mesh.vertices=vertices;mesh.uv=uv;mesh.triangles=triangles;mesh.RecalculateBounds();EditorUtility.SetDirty(mesh);
        path=Art+"Airborne electrum.mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!mat){mat=new Material(Shader.Find("Pyramid/Ferry flight wake"));AssetDatabase.CreateAsset(mat,path);}
        mat.SetTexture("_Grain",AssetDatabase.LoadAssetAtPath<Texture2D>(Art+"Anubis slip mask.png"));EditorUtility.SetDirty(mat);
        ReedMesh.Draw(pair,"Flight wake",mesh,mat).gameObject.SetActive(false);
    }

    [MenuItem("Tools/Afterimage/Bake ferry departure")]
    public static void BakeDeparture()
    {
        var group=PrefabUtility.LoadPrefabContents(Pair);
        try
        {
            group.SetActive(true);
            var actor=group.transform.Find("Anubis left").GetComponent<Animator>();
            var copy=Object.Instantiate(actor.gameObject);
            try {
                var model=copy.GetComponent<Animator>();model.cullingMode=AnimatorCullingMode.AlwaysAnimate;model.Rebind();model.Update(0);
                BuildDeparture(model,(AnimatorController)actor.runtimeAnimatorController,group.transform);
            }finally{Object.DestroyImmediate(copy);}
            group.SetActive(false);PrefabUtility.SaveAsPrefabAsset(group,Pair);AssetDatabase.SaveAssets();
        }finally{PrefabUtility.UnloadPrefabContents(group);}
    }
}
