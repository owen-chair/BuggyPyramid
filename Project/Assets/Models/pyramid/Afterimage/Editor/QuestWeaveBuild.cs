using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// The desktop shader intersects closed interval boxes. The mobile shader rasterizes
// their surfaces. At export only the latter needs shared rings and open internal joins.
public sealed class QuestWeaveBuild : IProcessSceneWithReport
{
    const string Art = "Assets/Models/pyramid/Afterimage/";
    // Route stations in Weave paths.cginc.
    const float BronzeEnd = 955.625f, RiverEnd = 1806.75f;
    public int callbackOrder => -5;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        var platform = report != null ? report.summary.platform : EditorUserBuildSettings.activeBuildTarget;
        if (platform != BuildTarget.Android || Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
        foreach (var root in scene.GetRootGameObjects())
        foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.transform.parent == null || filter.transform.parent.name != "Gemstone weave") continue;
            var renderer = filter.GetComponent<MeshRenderer>();
            if (!renderer || !renderer.sharedMaterial || renderer.sharedMaterial.shader.name != "Pyramid/Living gemstone") continue;
            Prepare(filter, renderer);
        }
    }

    internal static void Prepare(MeshFilter filter, MeshRenderer renderer)
    {
        var source = filter.sharedMesh;
        var stations = source.uv2;
        var headings = source.uv;
        var centres = new List<Vector4>();
        source.GetUVs(2, centres);
        var corners = source.colors32;
        var shared = new Dictionary<(byte lane, float station, byte g, byte b), int>();
        var vertices = new List<Vector3>();
        var rings = new List<Vector4>();
        var shapes = new List<Vector4>();
        var colour = new List<Color32>();
        var indices = new List<int>();
        // Keep the last complete span that overlaps the authored cloud boundary.
        float longest = 0;
        var remap = new int[8];
        float first = float.MaxValue, last = float.MinValue;
        for (int i = 0; i < stations.Length; i += 8)
        {
            var span = stations[i];
            if (span.x >= RiverEnd) continue;
            first = Mathf.Min(first, span.x);
            last = Mathf.Max(last, span.y);
            longest = Mathf.Max(longest, span.y - span.x);
        }
        if (last < first)
        {
            // The desktop scene includes a final carrier beyond the river handoff.
            renderer.enabled = false;
            filter.sharedMesh = null;
            renderer.sharedMaterials = Array.Empty<Material>();
            return;
        }
        for (int i = 0; i < stations.Length; i += 8)
        {
            Vector2 span = stations[i];
            // The desktop carrier builder extends past the last station; retire
            // exactly the same spans as the original vertex gate at riverEnd.
            if (span.x >= RiverEnd) continue;
            for (int j = 0; j < 8; j++)
            {
                int v = i + j;
                Color32 c = corners[v];
                bool end = c.a != 0;
                float station = end ? span.y : span.x;
                var key = (c.r, station, c.g, c.b);
                if (!shared.TryGetValue(key, out int index))
                {
                    index = vertices.Count;
                    shared.Add(key, index);
                    var path = centres[v];
                    float heading = end ? headings[v].y : headings[v].x;
                    vertices.Add(new Vector3(end ? path.z : path.x, 0, end ? path.w : path.y));
                    colour.Add(new Color32(c.r, c.g, c.b, 255));
                    float z = station - BronzeEnd, family = c.r >= 3 ? 1 : 0, shuttle = c.r - 3 * family;
                    float taper = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(BronzeEnd, BronzeEnd + 17, station)) *
                                  (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(RiverEnd - 32, RiverEnd, station)));
                    // Android packs UV0 as Half. Keep its values small. UV1
                    // preserves the route station and longitudinal phases as Float.
                    float width = (Mathf.Lerp(5.10f, 5.65f, family) + 1.06f*Mathf.Sin(.022f*z + shuttle*2 + .7f*family)) *
                                  (shuttle < 2 ? 1.08f : .84f);
                    rings.Add(new Vector4(Mathf.Sin(heading), Mathf.Cos(heading), taper, width));
                    shapes.Add(new Vector4(
                        .055f*z + 1.06f*Mathf.Sin(z*.012f + .5f) + .6f,
                        -.057f*z - 1.02f*Mathf.Sin(z*.010f - .4f) + 1.47f,
                        1.02f*Mathf.Sin(.018f*z + .69f*shuttle),
                        station));
                }
                remap[j] = index;
            }
            // Same transverse profile and winding, with one face between each
            // pair of hems. Only true outer ends need caps.
            void Triangle(int a, int b, int c)
            {
                indices.Add(remap[a]);
                indices.Add(remap[b]);
                indices.Add(remap[c]);
            }
            Triangle(0,4,7);Triangle(0,7,3);Triangle(1,2,6);Triangle(1,6,5);
            Triangle(0,1,5);Triangle(0,5,4);Triangle(3,7,6);Triangle(3,6,2);
            if (span.x==first){Triangle(0,2,1);Triangle(0,3,2);}
            if (span.y==last){Triangle(4,5,6);Triangle(4,6,7);}
        }
        var mesh = new Mesh { name = source.name + " (mobile surface)" };
        mesh.SetVertices(vertices);
        mesh.SetColors(colour);
        mesh.SetUVs(0, rings);
        mesh.SetUVs(1, shapes);
        mesh.SetTriangles(indices, 0);
        mesh.bounds = source.bounds;
        mesh.UploadMeshData(true);
        var opaque=AssetDatabase.LoadAssetAtPath<Shader>(Art+"Woven mineral mobile.shader");
        var crown=AssetDatabase.LoadAssetAtPath<Texture2D>(Art+"Woven crown.png");
        if (!opaque || !crown) throw new BuildFailedException("Missing mobile weave shader or baked crown.");
        var old=renderer.sharedMaterial;
        // Each draw carries its own route interval. Only the two end reaches need
        // pixel clipping; the nearby opaque mineral can use normal early depth.
        var mat=new Material(opaque){name=source.name+" (mobile mineral)"};
        foreach(string property in new[]{"_VaultStone","_FlutterScore","_Eddy"})
            mat.SetTexture(property,old.GetTexture(property));
        mat.SetTexture("_WovenCrown", crown);
        mat.SetVector("_Reach", new Vector4(first, last, longest, 0));
        filter.sharedMesh = mesh;
        renderer.sharedMaterial = mat;
    }

    [MenuItem("Tools/Afterimage/Bake mobile woven crown")]
    public static void BakeCrown()
    {
        var volume=AssetDatabase.LoadAssetAtPath<Material>(Art+"Living gemstone.mat").GetTexture("_Vapour");
        var mat=new Material(AssetDatabase.LoadAssetAtPath<Shader>(Art+"Editor/Bake woven crown.shader"));
        mat.SetTexture("_Vapour",volume);
        var dst=RenderTexture.GetTemporary(128,64,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
        var previous=RenderTexture.active;
        var image=new Texture2D(128,64,TextureFormat.RGB24,false,true);
        string path=Art+"Woven crown.png";
        try
        {
            Graphics.Blit(null,dst,mat);RenderTexture.active=dst;image.ReadPixels(new Rect(0,0,128,64),0,0);image.Apply();
            File.WriteAllBytes(path,image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active=previous;RenderTexture.ReleaseTemporary(dst);
            Object.DestroyImmediate(image);Object.DestroyImmediate(mat);
        }
        AssetDatabase.ImportAsset(path);
        var imp=(TextureImporter)AssetImporter.GetAtPath(path);
        imp.sRGBTexture=false;imp.mipmapEnabled=false;imp.maxTextureSize=128;
        imp.wrapModeU=TextureWrapMode.Clamp;imp.wrapModeV=TextureWrapMode.Repeat;
        imp.filterMode=FilterMode.Bilinear;imp.textureCompression=TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
    }
}
