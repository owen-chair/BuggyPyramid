using System;
using UnityEditor;

internal sealed class AndroidTextureSizeLimit : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/", StringComparison.Ordinal)) return;

        const int limit = 1024;
        var importer = (TextureImporter)assetImporter;
        var settings = importer.GetPlatformTextureSettings("Android");
        if (!settings.overridden) settings = importer.GetDefaultPlatformTextureSettings();
        if (settings.maxTextureSize <= limit) return;

        // Inherited compression and resize settings should follow the texture into its override.
        settings.name = "Android";
        settings.overridden = true;
        settings.maxTextureSize = limit;
        importer.SetPlatformTextureSettings(settings);
    }
}
