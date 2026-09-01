using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class Init : MonoBehaviour
{
    [SerializeField] private MMO_NetworkManager networkManagerPrefab;

    private IEnumerator Start()
    {
        MMO_NetworkManager manager = MMO_NetworkManager.singleton;
        if (manager == null)
        {
            if (networkManagerPrefab == null)
            {
                Debug.LogError("NetworkManager prefab is not assigned to Init.");
                yield break;
            }
            manager = Instantiate(networkManagerPrefab);
        }

        if (manager.StartupMode == MMO_NetworkManager.RuntimeMode.World)
        {
            _ = manager.StartWorldAsync();
            yield break;
        }

        _ = manager.ConnectGatewayAsync();
        while (!manager.GatewayConnectionFinished) yield return null;
        if (manager.IsGatewayReady) SceneManager.LoadScene("Login");
    }

    private void OnGUI()
    {
        MMO_NetworkManager manager = MMO_NetworkManager.singleton;
        string message = manager == null ? "Starting..." : manager.GatewayStatus;
        const float width = 520f;
        GUILayout.BeginArea(new Rect((Screen.width - width) * 0.5f, 50f, width, 130f), GUI.skin.box);
        GUILayout.Label("MMORPG");
        GUILayout.Space(8f);
        GUILayout.Label(message);
        GUILayout.EndArea();
    }
}
