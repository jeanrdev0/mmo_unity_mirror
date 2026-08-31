using MMO.Unity.Core.Protocol;
using UnityEngine;

public sealed class LoginDebugGUI : MonoBehaviour
{
    private string username = "admin";
    private string password = "admin";
    private string status = "Enter your credentials.";
    private bool waiting;

    private void OnEnable()
    {
        if (MMO_NetworkManager.singleton != null)
            MMO_NetworkManager.singleton.LoginResult += OnLoginResult;
    }

    private void OnDisable()
    {
        if (MMO_NetworkManager.singleton != null)
            MMO_NetworkManager.singleton.LoginResult -= OnLoginResult;
    }

    private void OnGUI()
    {
        const float width = 360f;
        GUILayout.BeginArea(new Rect((Screen.width - width) * 0.5f, 80f, width, 260f), GUI.skin.box);
        GUILayout.Label("MMORPG Login");
        GUILayout.Space(8f);
        GUILayout.Label("Username");
        username = GUILayout.TextField(username, 32);
        GUILayout.Label("Password");
        password = GUILayout.PasswordField(password, '*', 64);
        GUILayout.Space(10f);
        GUI.enabled = !waiting && MMO_NetworkManager.singleton != null && MMO_NetworkManager.singleton.IsGatewayConnected;
        if (GUILayout.Button(waiting ? "Logging in..." : "Login", GUILayout.Height(32f))) Submit();
        GUI.enabled = true;
        GUILayout.Space(8f);
        GUILayout.Label(status);
        GUILayout.EndArea();
    }

    private async void Submit()
    {
        waiting = true;
        status = "Sending login...";
        bool sent = await MMO_NetworkManager.singleton.LoginAsync(username.Trim(), password);
        if (!sent)
        {
            waiting = false;
            status = "Could not send login. Gateway is unavailable.";
        }
    }

    private void OnLoginResult(LoginResultMessage result)
    {
        waiting = false;
        status = result.Success ? "Login successful." : result.Error ?? "Login failed.";
    }
}
