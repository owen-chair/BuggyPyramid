using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UdonSharpEditor;
using VRC.Udon;
using VRC.Udon.Common;
using Object = UnityEngine.Object;

/// <summary>Build the physical cluster's shared meshes and bind them to the real buggy and its scene Udon
/// tables.</summary>
public static class SandRailDashboardBuilder
{
    internal const string Folder = "Assets/Models/Sand Rail/Cluster/";
    private const string Prefab = "Assets/prefabs/Pyramid Buggy.prefab";
    private const string Scene = "Assets/Scenes/VRCDefaultWorldScene.unity";
    private const string Node = "Baron/Sand rail/Instrument cluster";
    private const string DistantFace = "Distance instruments";
    private const string SeatOutline = "Driver bucket outline";
    private const int Stride = 13;
    [Serializable]
    private class Datum
    {
        public Vector3 centre;
        public float tiltDegrees, metresPerUnit;
    }

    [MenuItem("Tools/Pyramid/Rebuild Khepri dashboard")]
    public static void Rebuild()
    {
        // Explicitly preserve unsaved work when invoked interactively.
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        var previous = EditorSceneManager.GetSceneManagerSetup();
        var scene = EditorSceneManager.OpenScene(Scene);
        var material = Finish("Instrument print.png", "Lime instruments.mat", 1024);
        var fixedMaterial = Finish("Distance print.png", "Distance instruments.mat", 256);
        new SandRailDashboardMeshes().Generate();
        var meshes = AssetDatabase.LoadAllAssetsAtPath(Folder + "Instrument meshes.asset")
                         .OfType<Mesh>()
                         .ToDictionary(m => m.name);
        var datum = JsonUtility.FromJson<Datum>(
            AssetDatabase.LoadAssetAtPath<TextAsset>(Folder + "Dashboard datum.json").text);
        var prefab = PrefabUtility.LoadPrefabContents(Prefab);
        try
        {
            var car = prefab.GetComponent<PyramidBuggy>();
            foreach (string path in new[] { "InVehicleOnly/Gauges", "InVehicleOnly/StickDisplayCanvas" })
            {
                var obsolete = prefab.transform.Find(path);
                if (obsolete)
                    Object.DestroyImmediate(obsolete.gameObject);
            }
            car.instruments.runtimeAnimatorController = VehicleAnimator();
            var face = Child(prefab.transform.Find("Baron/Sand rail"), "Instrument cluster");
            face.localPosition = datum.centre;
            face.localRotation = Quaternion.Euler(datum.tiltDegrees, 0, 0);
            face.localScale = Vector3.one * datum.metresPerUnit;
            car.instrumentFace = Render(face, meshes["Instrument meshes"], material, true);
            car.speedDigits = Child(face, "Speed");
            car.accelerationDot = Child(face, "G marker");
            car.accelerationDot.localPosition = SandRailDashboardMeshes.OnPrint(755, 311, -1.6f);
            Render(car.accelerationDot, meshes["Accelerometer dot"], material, true);
            car.instrumentGlyphs = new MeshRenderer[18 * Stride];
            void Slot(int i, string name, float x, float y, float h, string candidates)
            {
                var group = Child(i >= 1 && i <= 3 ? car.speedDigits : face, name);
                group.localPosition = SandRailDashboardMeshes.OnPrint(x, y, -1.4f);
                group.localScale = new Vector3(h * .53f, h * .5f, 1);
                foreach (char ch in candidates)
                {
                    int glyph = ch == 'R' ? 10 : ch == 'N' ? 11 : ch == '-' ? 12 : ch - '0';
                    string key = ch == '-' ? "Dash" : ch.ToString();
                    car.instrumentGlyphs[i * Stride + glyph] = Render(Child(group, key), meshes[key], material, false);
                }
            }
            const string digits = "0123456789";
            Slot(0, "Gear", 146, 252, 93, "123456RN");
            for (int i = 0; i < 3; i++)
                Slot(1 + i, "Speed " + i, 363 + 74 * i, 252, 93, digits);
            float[] clockX = { 526, 569, 636, 679, 756, 799 };
            for (int i = 0; i < 6; i++)
                Slot(i + 4, "Clock " + i, clockX[i], 149, 43, (i == 2 || i == 4 ? "012345" : digits) + "-");
            for (int i = 0; i < 3; i++)
            {
                Slot(10 + i, "Fuel " + i, 865 + 25 * i, 224, 27, i == 0 ? "1" : digits);
                Slot(13 + i, "Hull " + i, 865 + 25 * i, 268, 27, i == 0 ? "1" : digits);
            }
            Slot(16, "G units", 837, 311, 30, digits);
            Slot(17, "G tenths", 879, 311, 30, digits);
            var distant = Child(face.parent, DistantFace);
            distant.SetLocalPositionAndRotation(face.localPosition, face.localRotation);
            distant.localScale = face.localScale;
            car.distantInstrumentFace = Render(distant, meshes[DistantFace], fixedMaterial, false);

            // The buckets are part of the single chassis draw. VRChat can outline an
            // explicitly listed disabled renderer, so the seat never needs a second normal draw.
            var seatMesh = AssetDatabase.LoadAllAssetsAtPath(Folder + SeatOutline + ".obj").OfType<Mesh>().Single();
            var outline = Render(Child(face.parent, SeatOutline), seatMesh, material, false);
            ConfigureSeatInteractions(car, outline);
            Bind(car, outline);
            PrefabUtility.SaveAsPrefabAsset(prefab, Prefab, out bool saved);
            if (!saved)
                throw new InvalidOperationException("Could not save the dashboard prefab.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(prefab);
        }

        // Each world instance overrides the VM's entire serialized variable table
        // (course marks, statistics and reset links). Merge the new prefab references into it.
        var cars = scene.GetRootGameObjects()
                       .SelectMany(g => g.GetComponentsInChildren<PyramidBuggy>(true))
                       .Where(c => PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(c) == Prefab)
                       .ToArray();
        if (cars.Length != 4)
            throw new InvalidOperationException("Expected four shared buggy instances.");
        foreach (var car in cars)
        {
            var face = car.transform.Find(Node);
            car.instrumentFace = face.GetComponent<MeshRenderer>();
            car.distantInstrumentFace = face.parent.Find(DistantFace).GetComponent<MeshRenderer>();
            car.speedDigits = face.Find("Speed");
            car.accelerationDot = face.Find("G marker");
            var source = PrefabUtility.GetCorrespondingObjectFromSource(car);
            car.instrumentGlyphs = source.instrumentGlyphs
                                       .Select(r => r ? face.Find(AnimationUtility.CalculateTransformPath(
                                                                      r.transform, source.instrumentFace.transform))
                                                            .GetComponent<MeshRenderer>()
                                                      : null)
                                       .ToArray();
            Bind(car, face.parent.Find(SeatOutline).GetComponent<MeshRenderer>());
        }
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("Could not save scene dashboard bindings.");
        AssetDatabase.SaveAssets();
        if (previous.Length > 0 && previous.All(s => !string.IsNullOrEmpty(s.path)))
            EditorSceneManager.RestoreSceneManagerSetup(previous);
    }

    internal static void ConfigureSeatInteractions(PyramidBuggy car, MeshRenderer driverOutline)
    {
        const string graphPath = "Packages/com.vrchat.worlds/Samples/UdonExampleScene/UdonProgramSources/SendEventOnInteract.asset";
        var graph = AssetDatabase.LoadAssetAtPath<AbstractUdonProgramSource>(graphPath);
        if (!graph || !graph.SerializedProgramAsset)
            throw new InvalidOperationException("Missing the SDK's local interaction relay.");
        var vehicle = UdonSharpEditorUtility.GetBackingUdonBehaviour(car);
        var bucket = driverOutline.GetComponent<MeshFilter>().sharedMesh;
        vehicle.interactText = "Drive buggy";
        FitBucketTrigger(car.seatAreas[0], driverOutline.transform, bucket.bounds, 1f);
        string[] requests = { nameof(PyramidBuggy._BoardFrontPassenger), nameof(PyramidBuggy._BoardRearLeft),
                              nameof(PyramidBuggy._BoardRearRight) };
        for (int index = 1; index < car.seats.Length; index++)
        {
            var station = car.seats[index];
            var area = station.GetComponent<BoxCollider>();
            var old = car.seatAreas[index];
            if (old && old.gameObject == car.gameObject)
                Object.DestroyImmediate(old); // The old chassis trigger would intercept the passenger click.
            car.seatAreas[index] = area;
            area.enabled = true;

            MeshRenderer outline;
            if (index == 1)
            {
                outline = Render(Child(station.transform, "Passenger bucket outline"), bucket, driverOutline.sharedMaterial, false);
                var offset = station.stationEnterPlayerLocation.position - car.seats[0].stationEnterPlayerLocation.position;
                outline.transform.SetPositionAndRotation(driverOutline.transform.position + offset, driverOutline.transform.rotation);
                FitBucketTrigger(area, outline.transform, bucket.bounds, -1f);
            }
            else
            {
                // The rear passengers hang onto the descending roll-cage tubes.
                // Outline the section of the existing tube beside this station.
                float side = index == 2 ? -1f : 1f;
                var top = new Vector3(side * .504f, 1.670f, -.980f);
                var bottom = new Vector3(side * .586f, 1.392f, -1.219f);
                var link = bottom - top;
                outline = Render(Child(station.transform, "Rear handhold outline"), Resources.GetBuiltinResource<Mesh>("Cylinder.fbx"),
                                 driverOutline.sharedMaterial, false);
                outline.transform.SetPositionAndRotation(car.transform.TransformPoint((top + bottom) * .5f),
                    car.transform.rotation * Quaternion.FromToRotation(Vector3.up, link));
                outline.transform.localScale = new Vector3(.068f, link.magnitude * .34f, .068f);
            }

            var relay = station.GetComponent<UdonBehaviour>();
            if (!relay) relay = station.gameObject.AddComponent<UdonBehaviour>();
            relay.SyncMethod = VRC.SDKBase.Networking.SyncType.None;
            relay.programSource = graph;
            var variables = new UdonVariableTable();
            variables.TryAddVariable(new UdonVariable<UdonBehaviour>("target", vehicle));
            variables.TryAddVariable(new UdonVariable<string>("eventName", requests[index - 1]));
            relay.AssignProgramAndVariables(graph.SerializedProgramAsset, variables);
            relay.OutlineRenderers = new Renderer[] { outline };
            relay.proximity = vehicle.proximity;
            relay.interactText = index == 1 ? "Ride as passenger" : index == 2 ? "Hang on at rear left" : "Hang on at rear right";
            ((ISerializationCallbackReceiver)relay).OnBeforeSerialize();
            EditorUtility.SetDirty(relay);
        }
    }

    private static void FitBucketTrigger(BoxCollider area, Transform outline, Bounds bucket, float side)
    {
        // Leave space between the two buckets. Extend each door's outboard edge
        // beyond the chassis hull so it can be selected from the ground.
        area.center = area.transform.InverseTransformPoint(outline.TransformPoint(bucket.center))
                      + new Vector3(side * .17f, .04f, 0f);
        area.size = bucket.size + new Vector3(.38f, .22f, .14f);
    }

    internal static void Bind(PyramidBuggy car, Renderer seatOutline)
    {
        for (int index = 1; index < car.seats.Length; index++)
            car.seatAreas[index] = car.seats[index].GetComponent<BoxCollider>();
        UdonSharpEditorUtility.CopyProxyToUdon(car);
        var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(car);
        backing.OutlineRenderers = new[] { seatOutline };
        foreach (string old in new[] { "speedText", "gearText", "lateralText", "longitudinalText", "gMarker",
                                       "dialPointer" })
            backing.publicVariables.RemoveVariable(old);
        ((ISerializationCallbackReceiver)backing).OnBeforeSerialize();
        EditorUtility.SetDirty(car);
        EditorUtility.SetDirty(backing);
        if (PrefabUtility.IsPartOfPrefabInstance(car))
        {
            PrefabUtility.RecordPrefabInstancePropertyModifications(car);
            PrefabUtility.RecordPrefabInstancePropertyModifications(backing);
        }
    }
    private static Transform Child(Transform parent, string name)
    {
        var t = parent.Find(name);
        if (!t)
        {
            t = new GameObject(name).transform;
            t.gameObject.layer = parent.gameObject.layer;
            t.SetParent(parent, false);
        }
        return t;
    }
    private static MeshRenderer Render(Transform node, Mesh mesh, Material material, bool enabled)
    {
        var filter = node.GetComponent<MeshFilter>();
        if (!filter)
            filter = node.gameObject.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        var r = node.GetComponent<MeshRenderer>();
        if (!r)
            r = node.gameObject.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.enabled = enabled;
        return r;
    }
    private static Material Finish(string print, string finish, int textureSize)
    {
        string art = Folder + print;
        var ti = (TextureImporter)AssetImporter.GetAtPath(art);
        ti.textureType = TextureImporterType.Default;
        ti.sRGBTexture = true;
        ti.mipmapEnabled = true;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.filterMode = FilterMode.Trilinear;
        ti.anisoLevel = 2;
        ti.maxTextureSize = textureSize;
        ti.npotScale = TextureImporterNPOTScale.None;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        var android = ti.GetPlatformTextureSettings("Android");
        android.overridden = true;
        android.format = TextureImporterFormat.ASTC_4x4;
        android.maxTextureSize = textureSize;
        ti.SetPlatformTextureSettings(android);
        ti.SaveAndReimport();
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "Cluster glass.shader");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(Folder + finish);
        if (!mat)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, Folder + finish);
        }
        mat.shader = shader;
        mat.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(art);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static RuntimeAnimatorController VehicleAnimator()
    {
        const string path = Folder + "Khepri mechanisms.controller";
        var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(path);
        if (!controller) throw new InvalidOperationException("Missing vehicle Animator at " + path);
        return controller;
    }
}
