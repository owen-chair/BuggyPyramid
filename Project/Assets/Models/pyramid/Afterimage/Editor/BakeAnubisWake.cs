using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Record release points on the dancing rig. A seek reconstructs the same wake
// directly from the song clock; no runtime emission, bone history or simulation.
public static partial class BakeAnubisWake
{
    const string Art = "Assets/Models/pyramid/Afterimage/";
    static readonly HumanBodyBones[] Anchors = {
        HumanBodyBones.LeftHand, HumanBodyBones.RightHand, HumanBodyBones.LeftHand,
        HumanBodyBones.RightHand, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg,
        HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot
    };

    [MenuItem("Tools/Afterimage/Bake Anubis slipstream wake")]
    public static void Bake()
    {
        var group = PrefabUtility.LoadPrefabContents(Art + "Anubis pair.prefab");
        var flutter = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        try
        {
            group.SetActive(true);
            flutter.LoadImage(File.ReadAllBytes(Art + "Afterimage flutter.png"));
            byte[] score = File.ReadAllBytes(Art + "Afterimage kick score.bytes");
            var times = new float[score.Length / 4];
            for (int i = 0; i < times.Length; i++)
                times[i] = .001f * (score[4*i] | score[4*i+1] << 8 | score[4*i+2] << 16);

            var vertices = new List<Vector3>();
            var clocks = new List<Vector4>();
            var shapes = new List<Vector4>();
            var colors = new List<Color32>();
            var indices = new List<int>();
            var corners = new[] { new Vector2(-1,-1), new Vector2(-1,1), new Vector2(1,1), new Vector2(1,-1) };
            var dancers = new[] {
                group.transform.Find("Anubis left").GetComponent<Animator>(),
                group.transform.Find("Anubis right").GetComponent<Animator>()
            };
            for (int side = 0; side < dancers.Length; side++)
            {
                var dancer = dancers[side];
                var random = new System.Random(3803 + 1097*side);
                float Roll() => (float)random.NextDouble();
                dancer.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                dancer.Rebind();
                dancer.Update(0f);
                int beat = 0;
                for (int eventIndex = 0; eventIndex < 390; eventIndex++)
                {
                    float age = 1.45f*(eventIndex+Roll())/390;
                    var note = flutter.GetPixelBilinear(age/1.5f, .5f);
                    float first = Mathf.Exp(-Mathf.Pow((age-.421f)/.18f, 2));
                    float second = Mathf.Exp(-Mathf.Pow((age-1.103f)/.155f, 2));
                    float rate = (.19f+.35f*note.b+.42f*first+.43f*second)
                                 * (1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.12f,1.45f,age)));
                    if (Roll() > rate) continue;
                    float t = AfterimageCrossing.AnubisFlutterStart + age;
                    PoseAt(dancer, side, score, times, ref beat, t);
                    int anchor = random.Next(Anchors.Length);
                    var p = ReleasePoint(group.transform, dancer.GetBoneTransform(Anchors[anchor]), anchor, random);
                    float sign = Mathf.Sign(dancer.transform.localPosition.x);
                    float life = Mathf.Min(1.5f-age, Mathf.Lerp(.059f,.139f,Roll()));
                    float length = anchor < 4 && Roll() < .40f ? Mathf.Lerp(.32f,.61f,Roll())
                                                           : Mathf.Lerp(.085f,.36f,Roll()*Roll());
                    length *= 1-.48f*second;
                    var shape = new Vector4(length,Mathf.Lerp(.0065f,.0165f,Roll()),
                        sign*Mathf.Lerp(-.06f,.17f,Roll()), Mathf.Lerp(-.035f,.10f,Roll()));
                    Color c = SparkColor((eventIndex+2*side)%7 == 0, random);
                    int j=vertices.Count;
                    foreach (var corner in corners)
                    {
                        vertices.Add(p);
                        clocks.Add(new Vector4(corner.x,corner.y,age,life));
                        shapes.Add(shape);
                        colors.Add(c);
                    }
                    indices.Add(j); indices.Add(j+1); indices.Add(j+2);
                    indices.Add(j); indices.Add(j+2); indices.Add(j+3);
                }
            }

            string path = Art+"Anubis wake.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh) { mesh=new Mesh { name="Anubis wake" }; AssetDatabase.CreateAsset(mesh,path); }
            mesh.Clear();
            mesh.SetVertices(vertices); mesh.SetUVs(0,clocks); mesh.SetUVs(1,shapes);
            mesh.SetColors(colors); mesh.SetTriangles(indices,0);
            // Includes the full backwards reach at 25 m/s and the posed lateral spread.
            mesh.bounds = new Bounds(new Vector3(0,1,-1.6f),new Vector3(5.2f,2.8f,6.4f));
            EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssets();
            BakeContinuation(group.transform,dancers,score,times);

        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(flutter);
            PrefabUtility.UnloadPrefabContents(group);
        }
        BakeStandingPower();
    }
}
