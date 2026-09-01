using UnityEngine;
using UnityEngine.SceneManagement;

public static class ClientDebugBootstrap
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Install(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Install(scene);

    private static void Install(Scene scene)
    {
        if (scene.name == "Login" && Object.FindAnyObjectByType<LoginDebugGUI>() == null)
            new GameObject("Login Debug GUI").AddComponent<LoginDebugGUI>();
        else if (scene.name == "CharacterSelect" && Object.FindAnyObjectByType<CharacterSelectDebugGUI>() == null)
            new GameObject("Character Select Debug GUI").AddComponent<CharacterSelectDebugGUI>();
        else if (scene.name == "CharacterCreate" && Object.FindAnyObjectByType<CharacterCreateDebugGUI>() == null)
            new GameObject("Character Create Debug GUI").AddComponent<CharacterCreateDebugGUI>();
    }
}
