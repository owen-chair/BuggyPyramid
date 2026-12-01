using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Rendering;

/// <summary>Rebind the Blender exchange meshes to the working buggy without changing its physics or stations.</summary>
public static class SandRailRigBuilder
{
    private const string Prefab = "Assets/prefabs/Pyramid Buggy.prefab";
    private const string Folder = "Assets/Models/Sand Rail/";
    private static readonly string[] Corners = { "FL", "FR", "RL", "RR" };

    [MenuItem("Tools/Pyramid/Rebind sand rail artwork")]
    public static void Rebuild()
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "Khepri sand rail.fbx");
        var skins = asset.GetComponentsInChildren<SkinnedMeshRenderer>(true).OrderBy(s => s.name).ToArray();
        if (skins.Length != 2 || skins[0].name != "SandRail_Detailed" || skins[1].name != "SandRail_Distance")
            throw new InvalidOperationException("The model must contain Detailed and Distance skinned meshes.");
        var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "Workshop finish.mat");
        if (!material) throw new InvalidOperationException("Missing Workshop finish material.");

        var prefab = PrefabUtility.LoadPrefabContents(Prefab);
        try
        {
            var car = prefab.GetComponent<PyramidBuggy>();
            var chassis = prefab.transform.Find("Baron"); // The existing wreck clip toggles this entire branch.
            var lod = chassis.GetComponentInChildren<LODGroup>(true);
            var levels = lod.GetLODs();
            var old = levels.Select(l => (SkinnedMeshRenderer)l.renderers.Single()).ToArray();
            var probe = old[0].probeAnchor;
            var rest = BindFrames(asset.transform, skins[0]);
            var rail = Child(chassis, "Sand rail");
            var handbrake = Child(rail, "Handbrake lever");
            handbrake.localPosition = Position(rest["Handbrake"]);
            var reset = Child(rail, "Dashboard reset");
            reset.localPosition = Position(rest["ResetButton"]);
            reset.localRotation = Quaternion.LookRotation(new Vector3(0f, .39f, -1f), Vector3.up);
            var resetCap = Child(reset, "Cap");
            var selector = Child(rail, "Transmission selector");
            selector.localPosition = Position(rest["ModeButton"]);
            selector.localRotation = reset.localRotation;
            var modeCap = Child(selector, "Cap");
            var targets = new Dictionary<string, Transform> {
                { "Frame", rail }, { "Handwheel", chassis.Find("CarArma/CarMain/SteeringWheel/SteeringWheelRot") },
                { "Handbrake", handbrake }, { "ResetButton", resetCap }, { "ModeButton", modeCap }
            };
            for (int i = 0; i < Corners.Length; i++)
            {
                string corner = Corners[i];
                var group = Child(rail, corner);
                Vector3 hub = Position(rest[corner + "_Spin"]);
                if ((hub - (car.mounts[i] - Vector3.up * .27f)).magnitude > .002f)
                    throw new InvalidOperationException("Wheel bind pose is off its surveyed mount: " + corner);
                foreach (string part in new[] { "Knuckle", "Lower", "Upper", "Barrel" })
                {
                    string name = corner + "_" + part;
                    var pivot = Child(group, part);
                    pivot.localPosition = part == "Knuckle" ? hub : Position(rest[name]);
                    targets[name] = pivot;
                }
                var shock = targets[corner + "_Barrel"];
                Vector3 eye = Position(rest[corner + "_Piston"]);
                var line = eye - shock.localPosition;
                shock.localRotation = Quaternion.LookRotation(line, Vector3.forward);
                var slider = Child(shock, "Piston");
                slider.localPosition = Vector3.forward * line.magnitude;
                targets[corner + "_Piston"] = slider;
                var spin = car.wheelHubs[i]; // Preserve the component's original serialized wheel references.
                foreach (var legacy in spin.GetComponentsInChildren<LookAtConstraint>(true))
                    UnityEngine.Object.DestroyImmediate(legacy);
                spin.SetParent(targets[corner + "_Knuckle"], false);
                spin.localPosition = Vector3.zero;
                spin.localRotation = Quaternion.identity;
                spin.localScale = Vector3.one;
                targets[corner + "_Spin"] = spin;
            }

            // FBX bone axes differ from Unity's wheel and shaft axes. Bind each imported
            // basis once below its mechanical pivot; both LODs share the same joint palette.
            var bindings = new Dictionary<string, Transform>();
            foreach (var pair in targets)
            {
                var parent = pair.Value;
                Matrix4x4 m = parent.worldToLocalMatrix * prefab.transform.localToWorldMatrix * rest[pair.Key];
                var adapter = Child(parent, "Sand rail bind " + pair.Key);
                Vector3 x = m.GetColumn(0), y = m.GetColumn(1), z = m.GetColumn(2);
                adapter.localPosition = Position(m);
                adapter.localRotation = Quaternion.LookRotation(z, y);
                adapter.localScale = new Vector3(Vector3.Dot(x, adapter.localRotation * Vector3.right), y.magnitude, z.magnitude);
                bindings[pair.Key] = adapter;
            }

            for (int i = 0; i < skins.Length; i++)
            {
                var source = skins[i];
                var match = BindFrames(asset.transform, source);
                foreach (var frame in match)
                    if ((Position(frame.Value) - Position(rest[frame.Key])).magnitude > .001f)
                        throw new InvalidOperationException("LOD joint disagreement: " + frame.Key);
                var node = Child(rail, source.name);
                node.gameObject.layer = lod.gameObject.layer;
                var renderer = node.GetComponent<SkinnedMeshRenderer>();
                if (!renderer) renderer = node.gameObject.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh = source.sharedMesh;
                renderer.sharedMaterial = material;
                renderer.bones = source.bones.Select(b => bindings[b.name]).ToArray();
                renderer.rootBone = rail;
                renderer.quality = SkinQuality.Bone2;
                renderer.localBounds = new Bounds(new Vector3(0, .83f, 0), new Vector3(3.30f, 2.23f, 4.30f));
                renderer.probeAnchor = probe;
                renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = true;
                renderer.skinnedMotionVectors = false;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                renderer.updateWhenOffscreen = false;
                levels[i].renderers = new Renderer[] { renderer };
                if (old[i] != renderer) UnityEngine.Object.DestroyImmediate(old[i]);
            }
            lod.SetLODs(levels);
            PrefabUtility.SaveAsPrefabAsset(prefab, Prefab, out var saved);
            if (!saved) throw new InvalidOperationException("Failed to save the vehicle prefab.");
        }
        finally { PrefabUtility.UnloadPrefabContents(prefab); }
    }

    private static Vector3 Position(Matrix4x4 matrix) => matrix.GetColumn(3);
    private static Dictionary<string, Matrix4x4> BindFrames(Transform model, SkinnedMeshRenderer skin)
    {
        var toVehicle = model.worldToLocalMatrix * skin.localToWorldMatrix;
        var matrices = skin.sharedMesh.bindposes;
        var result = new Dictionary<string, Matrix4x4>();
        for (int i = 0; i < skin.bones.Length; i++) result.Add(skin.bones[i].name, toVehicle * matrices[i].inverse);
        return result;
    }
    private static Transform Child(Transform parent, string name)
    {
        var t = parent.Find(name);
        if (!t) { t = new GameObject(name).transform; t.gameObject.layer = parent.gameObject.layer; t.SetParent(parent, false); }
        t.localPosition = Vector3.zero;
        t.localRotation = Quaternion.identity;
        t.localScale = Vector3.one;
        return t;
    }
}
