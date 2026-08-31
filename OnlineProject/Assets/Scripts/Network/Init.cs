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
        while (!manager.IsGatewayConnected) yield return null;
        SceneManager.LoadScene("Login");
    }
}
