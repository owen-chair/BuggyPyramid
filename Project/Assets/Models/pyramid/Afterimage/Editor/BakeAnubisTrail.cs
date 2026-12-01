using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static partial class BakeAnubisWake
{
    const int SlotsPerDancer = 20;
    const float SlotPeriod = .18f;
    const float TrailStart = AfterimageCrossing.AnubisFlutterStart + 1.18f;

    internal static void PoseAt(Animator dancer,int side,byte[] score,float[] times,ref int beat,float t)
    {
        while (beat+1 < times.Length && times[beat+1] <= t) beat++;
        var sample = new Vector4(-1,0,0,0);
        if (beat+1 < times.Length)
            sample = new Vector4(beat,Mathf.InverseLerp(times[beat],times[beat+1],t),0,score[4*beat+3]/255f);
        Vector3 pose = AfterimageCrossing.AnubisPose(sample,beat>0 ? score[4*(beat-1)+3]/255f : 0);
        dancer.SetFloat("BeatCycle",Mathf.Repeat(pose.x+.5f*side,1));
        dancer.SetFloat("KickStrength",pose.y);
        dancer.SetFloat("DanceFigure",pose.z);
        dancer.Update(.0001f);
    }

    static Vector3 ReleasePoint(Transform group,Transform bone,int anchor,System.Random random,bool airborne=false)
    {
        float Roll() => (float)random.NextDouble();
        Vector3 p = group.InverseTransformPoint(bone.position);
        p += new Vector3((Roll()-.4f)*.13f,(Roll()-.5f)*.11f,(Roll()-.55f)*.16f);
        if (anchor >= 6 && !airborne) p.y=Mathf.Max(.045f,p.y-.045f);
        return p;
    }

    static Color SparkColor(bool cyan,System.Random random)
    {
        float hue=(float)random.NextDouble();
        Color c=cyan ? Color.Lerp(new Color(.035f,.76f,1),new Color(.45f,1,1),hue)
                     : Color.Lerp(new Color(1,.58f,.045f),new Color(1,.94f,.58f),hue);
        if (PlayerSettings.colorSpace==ColorSpace.Linear) c=c.linear;
        c.a=Mathf.Lerp(.6f,1,(float)random.NextDouble());
        return c;
    }

    // The same release points, palette, taper and backwards motion as the entrance.
    // Record the actual dancing pose on each release; the GPU reads only the live slots.
    static void BakeContinuation(Transform pair,Animator[] dancers,byte[] score,float[] times)
    {
        var ride=UnityEngine.Object.FindObjectOfType<AfterimageCrossing>(true);
        if (!ride || !ride.score) throw new InvalidOperationException("Open the Afterimage ride scene to bake its wake.");
        float duration=ride.score.clip.length;
        float cruise=25*ride.routeLength/(25*duration-300);
        int cycles=Mathf.CeilToInt((duration-TrailStart)/SlotPeriod)+1;
        int width=Mathf.NextPowerOfTwo(cycles);
        var releases=new Color[width*2*SlotsPerDancer];
        var vertices=new List<Vector3>();
        var clocks=new List<Vector4>();
        var shapes=new List<Vector4>();
        var colors=new List<Color32>();
        var indices=new List<int>();
        var corners=new[]{new Vector2(-1,-1),new Vector2(-1,1),new Vector2(1,1),new Vector2(1,-1)};
        for (int side=0; side<dancers.Length; side++)
        {
            var dancer=dancers[side];
            var rig=dancer.transform.Find("Anubis rig").gameObject;
            var bones=Array.ConvertAll(Anchors,dancer.GetBoneTransform);
            var clip=AssetDatabase.LoadAssetAtPath<AnimationClip>(Art+(side==0 ? "Duet - passage to the ferry" : "Duet - answering palms")+".anim");
            var gather=AssetDatabase.LoadAssetAtPath<AnimationClip>(Art+"Ferry - gather the reeds.anim");
            var scull=AssetDatabase.LoadAssetAtPath<AnimationClip>(Art+"Ferry - push scull.anim");
            var brace=AssetDatabase.LoadAssetAtPath<AnimationClip>(Art+"Ferry - brace the catch.anim");
            var random=new System.Random(3863+971*side);
            float Roll() => (float)random.NextDouble();
            for (int slot=0; slot<SlotsPerDancer; slot++)
            {
                int row=side*SlotsPerDancer+slot;
                float offset=(slot+Roll())*SlotPeriod/SlotsPerDancer;
                float life=Mathf.Lerp(.075f,.139f,Roll());
                float length=slot%4==0 ? Mathf.Lerp(.32f,.61f,Roll()) : Mathf.Lerp(.085f,.36f,Roll()*Roll());
                var shape=new Vector4(length,Mathf.Lerp(.0065f,.0165f,Roll()),
                    (side==0 ? -1f : 1f)*Mathf.Lerp(-.06f,.17f,Roll()),Mathf.Lerp(-.035f,.10f,Roll()));
                var color=SparkColor((slot+side)%4==0,random);
                int first=vertices.Count;
                foreach (var corner in corners)
                {
                    vertices.Add(new Vector3(row,0,0));
                    clocks.Add(new Vector4(corner.x,corner.y,offset,life));
                    shapes.Add(shape);colors.Add(color);
                }
                indices.Add(first);indices.Add(first+1);indices.Add(first+2);
                indices.Add(first);indices.Add(first+2);indices.Add(first+3);
                int beat=0;
                for (int cycle=0; cycle<cycles; cycle++)
                {
                    float t=TrailStart+offset+cycle*SlotPeriod;
                    bool duet=t>=AfterimageCrossing.DuetStart && (side==0 || t<AfterimageCrossing.DuetEnd);
                    AfterimageCrossing.StageDancer(dancer.transform,side,t,Vector3.zero,Quaternion.identity);
                    if (side==0 && t>=AfterimageCrossing.Summon && gather && scull && brace)
                    {
                        while(beat+1<times.Length && times[beat+1]<=t)beat++;
                        Vector3 sample=AfterimageCrossing.ScullScore(t,beat,times,ride.strokeAccentOffset);
                        var rowingClip=sample.x==3 ? scull : sample.x==4 ? brace : gather;
                        rowingClip.SampleAnimation(rig,sample.y);
                    }
                    else if (duet)
                        clip.SampleAnimation(rig,Mathf.Min(t,AfterimageCrossing.DuetEnd)-AfterimageCrossing.DuetStart);
                    else PoseAt(dancer,side,score,times,ref beat,t);
                    // Long threads come from the wrists. Other dashes alternate
                    // among wrists, hips and heels as in the original release.
                    int anchor=random.Next(slot%4==0 ? 4 : Anchors.Length);
                    var p=ReleasePoint(pair,bones[anchor],anchor,random,side==0 && t>AfterimageCrossing.Takeoff);
                    // Velocity of DistanceAt on its final fifteen-second deceleration.
                    float v=Mathf.Clamp01((duration-t)/15);
                    releases[row*width+cycle]=new Color(p.x,p.y,p.z,cruise*v*v*(3-2*v));
                }
            }
        }

        string mapPath=Art+"Slipstream releases.asset";
        var map=AssetDatabase.LoadAssetAtPath<Texture2D>(mapPath);
        if (!map)
        {
            map=new Texture2D(width,SlotsPerDancer*2,TextureFormat.RGBAHalf,false,true) {name="Slipstream releases"};
            AssetDatabase.CreateAsset(map,mapPath);
        }
        else if (map.width!=width || map.height!=SlotsPerDancer*2)
            map.Reinitialize(width,SlotsPerDancer*2,TextureFormat.RGBAHalf,false);
        map.filterMode=FilterMode.Point;map.wrapMode=TextureWrapMode.Clamp;
        map.SetPixels(releases);map.Apply(false);EditorUtility.SetDirty(map);
        string meshPath=Art+"Continuing slipstream.asset";
        var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (!mesh) {mesh=new Mesh {name="Continuing slipstream"};AssetDatabase.CreateAsset(mesh,meshPath);}
        mesh.Clear();mesh.SetVertices(vertices);mesh.SetUVs(0,clocks);mesh.SetUVs(1,shapes);
        mesh.SetColors(colors);mesh.SetTriangles(indices,0);
        mesh.bounds=new Bounds(new Vector3(-6,1,-13),new Vector3(18,8,65));
        EditorUtility.SetDirty(mesh);
        string matPath=Art+"Continuing slipstream.mat";
        var material=AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (!material)
        {
            material=new Material(AssetDatabase.LoadAssetAtPath<Material>(Art+"Anubis wake.mat"));
            AssetDatabase.CreateAsset(material,matPath);
        }
        material.EnableKeyword("_TRAIL_RELEASES");
        material.SetTexture("_ReleaseMap",map);
        material.SetVector("_TrailClock",new Vector4(TrailStart,SlotPeriod,0,0));
        EditorUtility.SetDirty(material);AssetDatabase.SaveAssets();
    }
}
