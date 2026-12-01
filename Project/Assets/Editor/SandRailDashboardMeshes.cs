using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// All coordinates on the print are in artwork pixels, measured from its top left.
// Meshes face the driver (local -Z). Bars and legends share one draw surface.
internal sealed class SandRailDashboardMeshes
{
    private readonly List<Vector3> positions = new List<Vector3>();
    private readonly List<Vector2> uv = new List<Vector2>(), thresholds = new List<Vector2>();
    private readonly List<Color32> channels = new List<Color32>();
    private readonly List<int> indices = new List<int>();
    private static readonly Vector2 Ink = new Vector2(14f / 1024f, 1f - 12f / 384f);
    private Color32 channel;
    private float threshold, depth;
    private bool printed;

    internal static Vector3 OnPrint(float x, float y, float z) => new Vector3(x - 512f, 192f - y, z);

    private void Polygon(params Vector2[] points)
    {
        int first = positions.Count;
        float area = 0f;
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 p = points[i], q = points[(i + 1) % points.Length];
            area += p.x * q.y - q.x * p.y;
            positions.Add(new Vector3(p.x, p.y, depth));
            uv.Add(printed ? new Vector2(.5f + p.x / 1024f, .5f + p.y / 384f) : Ink);
            thresholds.Add(new Vector2(threshold, 0));
            channels.Add(channel);
        }
        for (int j = 2; j < points.Length; j++)
        {
            indices.Add(first);
            indices.Add(first + (area > 0 ? j : j - 1));
            indices.Add(first + (area > 0 ? j - 1 : j));
        }
    }

    private void Store(string name)
    {
        const string path = SandRailDashboardBuilder.Folder + "Instrument meshes.asset";
        Mesh mesh = null;
        foreach (var a in AssetDatabase.LoadAllAssetsAtPath(path))
            if (a is Mesh m && m.name == name)
            {
                mesh = m;
                break;
            }
        if (!mesh)
        {
            mesh = new Mesh { name = name };
            if (AssetDatabase.LoadMainAssetAtPath(path))
                AssetDatabase.AddObjectToAsset(mesh, path);
            else
                AssetDatabase.CreateAsset(mesh, path);
        }
        mesh.Clear();
        mesh.SetVertices(positions);
        mesh.SetUVs(0, uv);
        mesh.SetUVs(1, thresholds);
        mesh.SetColors(channels);
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        positions.Clear();
        uv.Clear();
        thresholds.Clear();
        channels.Clear();
        indices.Clear();
    }

    private void Strip(float x, float y, float width, float height, int count, float slant, Color32 selector)
    {
        channel = selector;
        depth = -.35f;
        for (int i = 0; i < count; i++)
        {
            threshold = (i + .5f) / count;
            float a = x + i * width / count, b = a + width / count - (count == 16 ? 3f : 1.7f);
            Polygon(OnPrint(a + slant, y, 0), OnPrint(b + slant, y, 0), OnPrint(b, y + height, 0),
                    OnPrint(a, y + height, 0));
        }
    }

    private void FaceSilhouette()
    {
        printed = true;
        Polygon(new Vector2(-493, -184), new Vector2(493, -184), new Vector2(512, -164), new Vector2(507, 88),
                new Vector2(413, 184), new Vector2(-413, 184), new Vector2(-507, 88), new Vector2(-512, -164));
        printed = false;
    }

    private void Face()
    {
        FaceSilhouette();
        Strip(252, 55, 571, 25, 16, 11, new Color32(255, 0, 0, 255));
        Strip(742, 214, 99, 19, 10, 0, new Color32(0, 255, 0, 255));
        Strip(742, 258, 99, 19, 10, 0, new Color32(0, 0, 255, 255));
        Store("Instrument meshes");
        channel = new Color32();
        threshold = depth = 0;
    }

    // Chamfered strokes, mitred ends and a slight rake give the LCD a common
    // silhouette from the narrow clock to the larger gear and speed windows.
    private void Stroke(float x1, float y1, float x2, float y2, float weight)
    {
        Vector2 a = new Vector2(x1 + .065f * y1, y1), b = new Vector2(x2 + .065f * y2, y2);
        Vector2 dir = (b - a).normalized, side = new Vector2(-dir.y, dir.x) * weight;
        Vector2 tip = dir * Mathf.Min(weight * .83f, (b - a).magnitude * .20f);
        Polygon(a, a + tip + side, b - tip + side, b, b - tip - side, a + tip - side);
    }
    private void Digit(int mask)
    {
        const float w = .127f;
        if ((mask & 1) != 0)
            Stroke(-.39f, .85f, .39f, .85f, w);
        if ((mask & 2) != 0)
            Stroke(.432f, .81f, .432f, .054f, w);
        if ((mask & 4) != 0)
            Stroke(.432f, -.054f, .432f, -.81f, w);
        if ((mask & 8) != 0)
            Stroke(-.39f, -.85f, .39f, -.85f, w);
        if ((mask & 16) != 0)
            Stroke(-.432f, -.81f, -.432f, -.054f, w);
        if ((mask & 32) != 0)
            Stroke(-.432f, .054f, -.432f, .81f, w);
        if ((mask & 64) != 0)
            Stroke(-.39f, 0, .39f, 0, w);
    }
    internal void Generate()
    {
        Face();
        int[] masks = { 63, 6, 91, 79, 102, 109, 125, 7, 127, 111 };
        for (int i = 0; i < 10; i++)
        {
            Digit(masks[i]);
            Store(i.ToString());
        }
        Digit(1 | 2 | 16 | 32 | 64);
        Stroke(-.30f, -.04f, .46f, -.91f, .12f);
        Store("R");
        Digit(2 | 4 | 16 | 32);
        Stroke(-.407f, .85f, .407f, -.85f, .117f);
        Store("N");
        Digit(64);
        Store("Dash");
        var points = new Vector2[10];
        for (int j = 0; j < points.Length; j++)
        {
            float a = 2f * Mathf.PI * j / points.Length;
            points[j] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 5.5f;
        }
        Polygon(points);
        Store("Accelerometer dot");
        FaceSilhouette();
        Store("Distance instruments");
        AssetDatabase.SaveAssets();
    }
}
