using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Offline authoring only. The player interpolates the finished, song-addressed frames.
// The slice order is shared by all billows so one draw can composite both banks in either eye.
public static class BakeAfterimageClouds
{
    const string Art = "Assets/Models/pyramid/Afterimage/";
    const int Frames = 384, Picks = 14, Layers = 6, Slices = 74;
    const int Cells = Picks * Layers + 5;

    [MenuItem("Tools/Afterimage/Bake cloud currents")]
    public static void Bake()
    {
        var ride = UnityEngine.Object.FindObjectOfType<AfterimageCrossing>(true);
        if (!ride) throw new InvalidOperationException("Open the Afterimage ride scene before baking.");
        var cells = MakeCells();
        var textures = new List<Texture2D>();
        var rt = new RenderTexture(Frames, Cells*4, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
            { enableRandomWrite = true };
        var previous = RenderTexture.active;
        try
        {
            rt.Create();
            var bake = AssetDatabase.LoadAssetAtPath<ComputeShader>(Art+"Editor/Cloud poses.compute");
            var route = Strip(RouteFrames(ride), textures);
            var score = Strip(ScoreFrames(ride), textures);
            int kernel = bake.FindKernel("Bake");
            bake.SetTexture(kernel, "_Route", route);
            bake.SetTexture(kernel, "_Score", score);
            bake.SetTexture(kernel, "_Strands", Strip(cells, textures));
            bake.SetTexture(kernel, "_Voice", AssetDatabase.LoadAssetAtPath<Texture2D>(Art+"Afterimage vocal contour.png"));
            bake.SetTexture(kernel, "_Poses", rt);
            bake.Dispatch(kernel, (Frames+7)/8, (Cells+3)/4, 1);
            RenderTexture.active = rt;
            var poses = new Texture2D(Frames, Cells*4, TextureFormat.RGBAHalf, false, true);
            textures.Add(poses);
            poses.ReadPixels(new Rect(0,0,Frames,Cells*4),0,0);
            poses.Apply();
            string path = Art+"Billow motion.exr";
            File.WriteAllBytes(path, poses.EncodeToEXR(Texture2D.EXRFlags.CompressZIP));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.sRGBTexture=false; imp.mipmapEnabled=false; imp.npotScale=TextureImporterNPOTScale.None;
            imp.wrapMode=TextureWrapMode.Clamp; imp.filterMode=FilterMode.Bilinear; imp.textureCompression=TextureImporterCompression.Uncompressed;
            foreach (var platform in new[]{"Standalone","Android"})
            {
                var settings=imp.GetPlatformTextureSettings(platform);
                settings.overridden=true; settings.format=TextureImporterFormat.RGBAHalf;
                imp.SetPlatformTextureSettings(settings);
            }
            imp.SaveAndReimport();
            var mesh = MakeMesh(cells, route.GetPixels());
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(Art+"Cloud slices.asset");
            if (existing)
            {
                EditorUtility.CopySerialized(mesh,existing);
                UnityEngine.Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
            }
            else AssetDatabase.CreateAsset(mesh,Art+"Cloud slices.asset");
            var mat=AssetDatabase.LoadAssetAtPath<Material>(Art+"Luminous billows.mat");
            if (!mat)
            {
                mat=new Material(Shader.Find("Pyramid/Luminous billows")) {enableInstancing=true};
                AssetDatabase.CreateAsset(mat,Art+"Luminous billows.mat");
            }
            mat.SetTexture("_Density",AssetDatabase.LoadAssetAtPath<Texture3D>(Art+"Billow density.png"));
            mat.SetTexture("_Relief",AssetDatabase.LoadAssetAtPath<Texture3D>(Art+"Billow crown relief.png"));
            mat.SetTexture("_Poses",AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            if (!mat.GetTexture("_Density")) throw new InvalidOperationException("Missing 3D billow density texture.");
            BakeCastLight(mat, cells);
            var river=AssetDatabase.LoadAssetAtPath<Material>(Art+"Moonlit river.mat");
            river.SetTexture("_Eddy",AssetDatabase.LoadAssetAtPath<Texture2D>(Art+"Cobalt eddy.png"));
            EditorUtility.SetDirty(mat); EditorUtility.SetDirty(river);
            AssetDatabase.SaveAssets();
        }
        finally
        {
            RenderTexture.active=previous;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            foreach (var tex in textures) UnityEngine.Object.DestroyImmediate(tex);
        }
    }

    [MenuItem("Tools/Afterimage/Bake cloud cast light")]
    public static void BakeCurrentCastLight()
    {
        var material=AssetDatabase.LoadAssetAtPath<Material>(Art+"Luminous billows.mat");
        BakeCastLight(material,MakeCells());
        AssetDatabase.SaveAssets();
    }

    static void BakeCastLight(Material material,Color[] cells)
    {
        var poses=material.GetTexture("_Poses");
        var shape=material.GetTexture("_Density");
        if (!poses || !shape) throw new InvalidOperationException("Bake and assign the cloud poses and volume first.");
        var bake=AssetDatabase.LoadAssetAtPath<ComputeShader>(Art+"Editor/Billow shadows.compute");
        var output=new RenderTexture(poses.width,cells.Length,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear)
            {enableRandomWrite=true};
        var temporary=new List<Texture2D>();
        var previous=RenderTexture.active;
        try
        {
            output.Create();
            int kernel=bake.FindKernel("Cast");
            if (!bake.IsSupported(kernel)) throw new InvalidOperationException("Cloud shadow bake needs a supported compute kernel.");
            bake.SetTexture(kernel,"_PoseInput",poses);
            bake.SetTexture(kernel,"_Form",shape);
            bake.SetTexture(kernel,"_Cells",Strip(cells,temporary));
            bake.SetTexture(kernel,"_Lighting",output);
            for(int f=0;f<poses.width;f+=16)
            {
                bake.SetInt("_FirstFrame",f);
                bake.Dispatch(kernel,2,(cells.Length+3)/4,1);
            }
            RenderTexture.active=output;
            var pixels=new Texture2D(poses.width,cells.Length,TextureFormat.RGBA32,false,true);
            temporary.Add(pixels);
            pixels.ReadPixels(new Rect(0,0,poses.width,cells.Length),0,0,false);
            pixels.Apply();
            var probes = pixels.GetPixels32();
            if (!probes.Any(p => p.r < 220) || !probes.Any(p => p.r == 255))
                throw new InvalidOperationException("Cloud shadow bake returned no usable light range.");
            const string path=Art+"Billow cast light.png";
            File.WriteAllBytes(path,pixels.EncodeToPNG());
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            material.SetTexture("_CastLight",AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            EditorUtility.SetDirty(material);
        }
        finally
        {
            RenderTexture.active=previous;
            output.Release();
            UnityEngine.Object.DestroyImmediate(output);
            foreach(var tex in temporary) UnityEngine.Object.DestroyImmediate(tex);
        }
    }

    static Color[] MakeCells()
    {
        var cells=new Color[Cells];
        var random=new System.Random(2311);
        for (int lane=0; lane<Layers; lane++)
            for (int j=0;j<Picks;j++)
                cells[lane*Picks+j]=new Color(lane,-120+(j+(lane*.382f)%1f)*(306f/Picks),
                                               (float)random.NextDouble(),0);
        cells[Cells-5]=new Color(1,32,.23f,.55f);
        cells[Cells-4]=new Color(4,55,.72f,.55f);
        cells[Cells-3]=new Color(2,40,.52f,.76f);
        cells[Cells-2]=new Color(5,48,.35f,.76f);
        cells[Cells-1]=new Color(4,36,.86f,1);
        return cells;
    }

    static Color[] RouteFrames(AfterimageCrossing ride)
    {
        var frames=new Color[952];
        float spacing=ride.routeLength/(ride.route.Length-1);
        for (int j=0;j<frames.Length;j++)
        {
            float k=(1200+j)/spacing;
            int i=(int)k;
            float u=k-i;
            var p=Vector3.LerpUnclamped(ride.route[i],ride.route[i+1],u*u*(3-2*u))
                +(ride.tangents[i]*(1-u)-ride.tangents[i+1]*u)*(u*(1-u)*spacing);
            var f=Vector3.Lerp(ride.tangents[i],ride.tangents[i+1],u).normalized;
            frames[j]=new Color(p.x,p.z,f.z,-f.x);
        }
        return frames;
    }

    static Color[] ScoreFrames(AfterimageCrossing ride)
    {
        var bytes=ride.kickScore.bytes;
        var onsets=new float[bytes.Length/4];
        for (int i=0;i<onsets.Length;i++)
            onsets[i]=(bytes[4*i]+(bytes[4*i+1]<<8)+(bytes[4*i+2]<<16))*.001f;
        var frames=new Color[Frames];
        for (int i=0;i<Frames;i++)
        {
            float t=Mathf.Lerp(65.460f,78.266f,i/(float)(Frames-1));
            int k=Array.BinarySearch(onsets,t);
            if(k<0) k=~k-1;
            float beat=k+Mathf.InverseLerp(onsets[k],onsets[k+1],t);
            float station=(25*t-112.5f)*ride.routeLength/(25*ride.score.clip.length-300f);
            frames[i]=new Color(t,station,beat,bytes[4*k+3]/255f);
        }
        return frames;
    }

    static Texture2D Strip(Color[] values,List<Texture2D> owned)
    {
        var tex=new Texture2D(values.Length,1,TextureFormat.RGBAFloat,false,true);
        tex.SetPixels(values); tex.Apply(); owned.Add(tex);
        return tex;
    }

    static Mesh MakeMesh(Color[] cells,Color[] route)
    {
        var corners=new[]{new Vector2(-1,-1),new Vector2(1,-1),new Vector2(1,1),new Vector2(-1,1)};
        var vertices=new List<Vector3>();
        var data=new List<Vector4>();
        var steps=new List<Vector4>();
        var triangles=new List<int>();
        for (int j=Slices-1;j>=0;j--)
        {
            float a=SliceDepth(j), b=SliceDepth(j+1);
            float mobileFar=SliceDepth(Math.Min(j+3,Slices));
            float mobileDepth=j%3==0 ? (a+mobileFar)*.5f : -1;
            for (int k=0;k<Cells;k++)
            {
                int start=vertices.Count;
                var c=cells[k];
                for(int n=0;n<4;n++)
                {
                    vertices.Add(new Vector3(corners[n].x,corners[n].y,(a+b)*.5f));
                    data.Add(new Vector4((4*k+.5f)/(4*Cells),c.r>=3?1:0,c.b,c.a));
                    steps.Add(new Vector4(b-a,c.r>=3?1:0,mobileDepth,mobileFar-a));
                }
                triangles.Add(start); triangles.Add(start+1); triangles.Add(start+2);
                triangles.Add(start); triangles.Add(start+2); triangles.Add(start+3);
            }
        }
        var mesh=new Mesh {name="Cloud slices"};
        mesh.SetVertices(vertices); mesh.SetUVs(0,data); mesh.SetUVs(1,steps);
        mesh.SetTriangles(triangles,0,false);
        var first=route[190];
        var bounds=new Bounds(new Vector3(first.r,5,first.g),Vector3.zero);
        for(int i=190;i<880;i++)
            bounds.Encapsulate(new Vector3(route[i].r,5,route[i].g));
        bounds.Expand(new Vector3(110,105,110));
        mesh.bounds=bounds;
        return mesh;
    }

    static float SliceDepth(int i)
    {
        float u=i/(float)Slices;
        return .10f+13f*(Mathf.Exp(2.83f*u)-1);
    }
}
