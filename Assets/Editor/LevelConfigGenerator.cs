using UnityEditor;
using UnityEngine;

public static class LevelConfigGenerator
{
    public static LevelConfig CreateLevelAsset(LevelGeneratorSettings settings, int maxAttempts = 300)
    {
        if (settings == null)
        {
            Debug.LogError("Generator settings are required.");
            return null;
        }

        string folder = string.IsNullOrWhiteSpace(settings.outputFolder) ? "Assets" : settings.outputFolder;
        if (!AssetDatabase.IsValidFolder(folder))
        {
            Debug.LogError($"Output folder does not exist: {folder}");
            return null;
        }

        int seed = Random.Range(1, int.MaxValue);
        LevelConfig level = RuntimeLevelGenerator.Generate(settings, seed, maxAttempts);
        if (level == null)
            return null;

        string baseName = string.IsNullOrWhiteSpace(settings.levelNamePrefix)
            ? "GeneratedLevel"
            : settings.levelNamePrefix;

        string path = AssetDatabase.GenerateUniqueAssetPath($"{folder}/{baseName}.asset");
        AssetDatabase.CreateAsset(level, path);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        EditorUtility.FocusProjectWindow();
        Selection.activeObject = level;
        return level;
    }
}
