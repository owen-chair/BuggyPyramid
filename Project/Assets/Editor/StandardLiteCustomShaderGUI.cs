using UnityEditor;
using UnityEngine;

public sealed class StandardLiteCustomShaderGUI : ShaderGUI
{
    private static void SetKeyword(Material mat, string keyword, bool enabled)
    {
        if (enabled) mat.EnableKeyword(keyword);
        else mat.DisableKeyword(keyword);
    }

    public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] props)
    {
        var material = materialEditor.target as Material;
        if (material == null)
            return;

        MaterialProperty mainTex = FindProperty("_MainTex", props, false);
        MaterialProperty color = FindProperty("_Color", props, false);

        MaterialProperty metallicGlossMap = FindProperty("_MetallicGlossMap", props, false);
        MaterialProperty metallic = FindProperty("_Metallic", props, false);
        MaterialProperty glossiness = FindProperty("_Glossiness", props, false);

        MaterialProperty bumpMap = FindProperty("_BumpMap", props, false);
        MaterialProperty bumpScale = FindProperty("_BumpScale", props, false);

        MaterialProperty occlusionMap = FindProperty("_OcclusionMap", props, false);
        MaterialProperty occlusionStrength = FindProperty("_OcclusionStrength", props, false);

        MaterialProperty emissionMap = FindProperty("_EmissionMap", props, false);
        MaterialProperty emissionColor = FindProperty("_EmissionColor", props, false);

        MaterialProperty specularHighlights = FindProperty("_SpecularHighlights", props, false);
        MaterialProperty glossyReflections = FindProperty("_GlossyReflections", props, false);

        MaterialProperty enableGeoSpecAA = FindProperty("_EnableGeometricSpecularAA", props, false);
        MaterialProperty specAAVar = FindProperty("_SpecularAAScreenSpaceVariance", props, false);
        MaterialProperty specAATh = FindProperty("_SpecularAAThreshold", props, false);

        MaterialProperty lightmapType = FindProperty("_LightmapType", props, false);

        // --- Main
        EditorGUILayout.LabelField("Main", EditorStyles.boldLabel);
        if (mainTex != null)
            materialEditor.TexturePropertySingleLine(new GUIContent("Albedo"), mainTex, color);
        else if (color != null)
            materialEditor.ShaderProperty(color, "Color");

        // --- PBR
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Metallic / Smoothness", EditorStyles.boldLabel);
        if (metallicGlossMap != null)
            materialEditor.TexturePropertySingleLine(new GUIContent("Metallic (R) Smoothness (A)"), metallicGlossMap);
        if (metallic != null)
            materialEditor.ShaderProperty(metallic, metallic.displayName);
        if (glossiness != null)
            materialEditor.ShaderProperty(glossiness, glossiness.displayName);

        // --- Normal
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Normal", EditorStyles.boldLabel);
        if (bumpMap != null)
            materialEditor.TexturePropertySingleLine(new GUIContent("Normal Map"), bumpMap, bumpScale);
        else if (bumpScale != null)
            materialEditor.ShaderProperty(bumpScale, bumpScale.displayName);

        // --- Occlusion
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Occlusion", EditorStyles.boldLabel);
        if (occlusionMap != null)
            materialEditor.TexturePropertySingleLine(new GUIContent("Occlusion (G)"), occlusionMap, occlusionStrength);
        else if (occlusionStrength != null)
            materialEditor.ShaderProperty(occlusionStrength, occlusionStrength.displayName);

        // --- Emission
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Emission", EditorStyles.boldLabel);
        if (emissionMap != null)
            materialEditor.TexturePropertySingleLine(new GUIContent("Emission"), emissionMap, emissionColor);
        else if (emissionColor != null)
            materialEditor.ShaderProperty(emissionColor, emissionColor.displayName);

        // --- Options
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Options", EditorStyles.boldLabel);
        if (specularHighlights != null)
            materialEditor.ShaderProperty(specularHighlights, specularHighlights.displayName);

        using (new EditorGUI.DisabledScope(true))
        {
            // Reflections are forced off at compile-time in this project.
            if (glossyReflections != null)
                materialEditor.ShaderProperty(glossyReflections, glossyReflections.displayName);
        }

        if (enableGeoSpecAA != null)
            materialEditor.ShaderProperty(enableGeoSpecAA, enableGeoSpecAA.displayName);
        if (specAAVar != null)
            materialEditor.ShaderProperty(specAAVar, specAAVar.displayName);
        if (specAATh != null)
            materialEditor.ShaderProperty(specAATh, specAATh.displayName);

        if (lightmapType != null)
            materialEditor.ShaderProperty(lightmapType, lightmapType.displayName);

        // --- Keywords
        // ToggleOff properties typically map to *_OFF keywords when value == 1.
        if (specularHighlights != null)
            SetKeyword(material, "_SPECULARHIGHLIGHTS_OFF", specularHighlights.floatValue > 0.5f);

        // Emission keyword
        bool emissionEnabled = false;
        if (emissionMap != null && emissionMap.textureValue != null)
            emissionEnabled = true;
        if (emissionColor != null)
        {
            var c = emissionColor.colorValue;
            emissionEnabled |= (c.maxColorComponent > 0.0001f);
        }
        SetKeyword(material, "_EMISSION", emissionEnabled);

        // Geometric spec AA keyword
        if (enableGeoSpecAA != null)
            SetKeyword(material, "_ENABLE_GEOMETRIC_SPECULAR_AA", enableGeoSpecAA.floatValue > 0.5f);

        // Bakery MonoSH selection via _LightmapType
        if (lightmapType != null)
        {
            int lt = Mathf.RoundToInt(lightmapType.floatValue);
            SetKeyword(material, "_MONOSH_SPECULAR", lt == 1);
            SetKeyword(material, "_MONOSH_NOSPECULAR", lt == 2);
        }
        else
        {
            SetKeyword(material, "_MONOSH_SPECULAR", false);
            SetKeyword(material, "_MONOSH_NOSPECULAR", false);
        }

        // Reflections forced off in shader, but keep keyword off too.
        SetKeyword(material, "_GLOSSYREFLECTIONS_OFF", true);

        // Ensure changes persist.
        if (GUI.changed)
            EditorUtility.SetDirty(material);
    }
}
