using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public class BoulderPathFromSurfaceTool : EditorWindow
{
    [SerializeField] private Boulder m_Boulder;
    [SerializeField] private Transform m_PathParent;
    [SerializeField] private GameObject m_PathSurface;
    [SerializeField] private Transform m_PointA;
    [SerializeField] private Transform m_PointB;

    [SerializeField] private float m_StepDistance = 1f;
    [SerializeField] private float m_NormalOffsetDistance = 0.25f;
    [SerializeField] private int m_PointCount = 10;

    [MenuItem("Tools/Level/Generate Boulder Path From Surface")]
    private static void Open()
    {
        GetWindow<BoulderPathFromSurfaceTool>("Boulder Path");
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Generate Boulder Path From Surface", EditorStyles.boldLabel);
        EditorGUILayout.Space();

        m_Boulder = (Boulder)EditorGUILayout.ObjectField("Boulder", m_Boulder, typeof(Boulder), true);
        m_PathParent = (Transform)EditorGUILayout.ObjectField("BoulderPath Parent", m_PathParent, typeof(Transform), true);
        m_PathSurface = (GameObject)EditorGUILayout.ObjectField("PathSurface", m_PathSurface, typeof(GameObject), true);
        m_PointA = (Transform)EditorGUILayout.ObjectField("Point A", m_PointA, typeof(Transform), true);
        m_PointB = (Transform)EditorGUILayout.ObjectField("Point B", m_PointB, typeof(Transform), true);

        EditorGUILayout.Space();
        m_StepDistance = EditorGUILayout.FloatField("Step Distance", m_StepDistance);
        m_NormalOffsetDistance = EditorGUILayout.FloatField("Normal Offset Distance", m_NormalOffsetDistance);
        m_PointCount = EditorGUILayout.IntField("Point Count", m_PointCount);

        bool canGenerate = m_Boulder != null
                           && m_PathParent != null
                           && m_PathSurface != null
                           && m_PointA != null
                           && m_PointB != null;

        using (new EditorGUI.DisabledScope(!canGenerate))
        {
            if (GUILayout.Button("Generate Path"))
            {
                Generate();
            }
        }

        if (!canGenerate)
        {
            EditorGUILayout.HelpBox(
                "Assign Boulder, BoulderPath Parent, PathSurface, and two points (A and B).",
                MessageType.Info);
        }
    }

    private void Generate()
    {
        if (m_Boulder == null) return;
        if (m_PathParent == null) return;
        if (m_PathSurface == null) return;
        if (m_PointA == null) return;
        if (m_PointB == null) return;

        if (m_PointCount <= 0)
        {
            EditorUtility.DisplayDialog("Boulder Path", "Point Count must be > 0.", "OK");
            return;
        }

        float step = m_StepDistance;
        if (float.IsNaN(step) || float.IsInfinity(step) || step <= 0f)
        {
            EditorUtility.DisplayDialog("Boulder Path", "Step Distance must be > 0.", "OK");
            return;
        }

        float normalOffset = m_NormalOffsetDistance;
        if (float.IsNaN(normalOffset) || float.IsInfinity(normalOffset)) normalOffset = 0f;

        Vector3 dir = m_PointB.position - m_PointA.position;
        float mag = dir.magnitude;
        if (mag < 0.0001f)
        {
            EditorUtility.DisplayDialog("Boulder Path", "Point A and Point B are too close to derive a direction.", "OK");
            return;
        }
        dir /= mag;

        Collider surfaceCollider = m_PathSurface.GetComponent<Collider>();
        if (surfaceCollider == null)
        {
            EditorUtility.DisplayDialog("Boulder Path", "PathSurface must have a Collider (e.g., MeshCollider).", "OK");
            return;
        }

        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Generate Boulder Path");

        Undo.RecordObject(m_Boulder, "Generate Boulder Path");

        List<Transform> points = new List<Transform>();
        if (m_Boulder.m_PathPoints != null && m_Boulder.m_PathPoints.Length > 0)
        {
            points.AddRange(m_Boulder.m_PathPoints);
        }

        Vector3 currentPos = m_PointB.position;
        Quaternion pointRotation = m_PointB.rotation;

        int created = 0;
        const float maxDistance = 100000f;

        for (int i = 0; i < m_PointCount; i++)
        {
            Vector3 samplePos = currentPos + (dir * step);
            Ray ray = new Ray(samplePos + (Vector3.up * 0.01f), Vector3.down);

            RaycastHit hit;
            if (!surfaceCollider.Raycast(ray, out hit, maxDistance))
            {
                EditorUtility.DisplayDialog("Boulder Path", "Raycast did not hit PathSurface. Stopped early.", "OK");
                break;
            }

            Vector3 newPos = hit.point + (hit.normal * normalOffset);

            GameObject go = new GameObject($"PathPoint_{m_PathParent.childCount + 1}");
            Undo.RegisterCreatedObjectUndo(go, "Generate Boulder Path");

            Transform t = go.transform;
            t.SetParent(m_PathParent, true);
            t.position = newPos;
            t.rotation = pointRotation;
            t.localScale = Vector3.one;

            points.Add(t);
            currentPos = newPos;
            created++;
        }

        m_Boulder.m_PathPoints = points.ToArray();
        EditorUtility.SetDirty(m_Boulder);

        Undo.CollapseUndoOperations(undoGroup);

        if (created > 0)
        {
            Selection.activeObject = m_PathParent;
        }
    }
}
