#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[InitializeOnLoad]
public static class Bootstrap
{
    private const string InitScenePath = "Assets/Scenes/Init.unity";

    static Bootstrap()
    {
        SceneAsset initScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(InitScenePath);
        if (initScene == null)
        {
            Debug.LogError($"Editor bootstrap could not find {InitScenePath}.");
            return;
        }

        EditorSceneManager.playModeStartScene = initScene;
    }
}
#endif
