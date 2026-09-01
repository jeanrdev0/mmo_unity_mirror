using MMO.Unity.Core.Protocol;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class LoginUI : MonoBehaviour
{
    [SerializeField] private PanelRenderer panelRenderer;

    private TextField usernameField;
    private TextField passwordField;
    private Button loginButton;
    private Label statusLabel;
    private bool waiting;

    private void Awake()
    {
        panelRenderer = panelRenderer != null ? panelRenderer : GetComponent<PanelRenderer>();
        if (panelRenderer == null)
        {
            Debug.LogError("PanelRenderer was not found in the Login scene.");
            return;
        }

        panelRenderer.RegisterUIReloadCallback(OnUiReloaded);
    }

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

    private void OnUiReloaded(PanelRenderer _, VisualElement rootElement)
    {
        usernameField = rootElement.Q<TextField>("username-field");
        passwordField = rootElement.Q<TextField>("password-field");
        loginButton = rootElement.Q<Button>("login-button");
        statusLabel = rootElement.Q<Label>("login-status");

        if (usernameField == null || passwordField == null || loginButton == null || statusLabel == null)
        {
            Debug.LogError("LoginTemplate.uxml does not contain all required elements.");
            return;
        }

        passwordField.isPasswordField = true;
        loginButton.clicked += Submit;
        usernameField.RegisterCallback<KeyDownEvent>(OnFieldKeyDown);
        passwordField.RegisterCallback<KeyDownEvent>(OnFieldKeyDown);

#if UNITY_EDITOR
        if (string.IsNullOrEmpty(usernameField.value)) usernameField.value = "admin";
        if (string.IsNullOrEmpty(passwordField.value)) passwordField.value = "admin";
#endif

        SetWaiting(waiting);
        usernameField.Focus();
    }

    private void OnFieldKeyDown(KeyDownEvent eventData)
    {
        if (eventData.keyCode != KeyCode.Return && eventData.keyCode != KeyCode.KeypadEnter)
            return;

        eventData.StopPropagation();
        Submit();
    }

    private async void Submit()
    {
        if (waiting)
            return;

        MMO_NetworkManager manager = MMO_NetworkManager.singleton;
        if (manager == null || !manager.IsGatewayConnected)
        {
            ShowStatus("The server connection is unavailable.", true);
            return;
        }

        string username = usernameField.value.Trim();
        string password = passwordField.value;
        if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password))
        {
            ShowStatus("Enter your username and password.", true);
            return;
        }

        SetWaiting(true);
        ShowStatus("Signing in...", false);
        if (!await manager.LoginAsync(username, password))
        {
            SetWaiting(false);
            ShowStatus("Could not send login. The server is unavailable.", true);
        }
    }

    private void OnLoginResult(LoginResultMessage result)
    {
        SetWaiting(false);
        ShowStatus(result.Success ? "Login successful." : result.Error ?? "Login failed.", !result.Success);
    }

    private void SetWaiting(bool value)
    {
        waiting = value;
        if (usernameField != null) usernameField.SetEnabled(!value);
        if (passwordField != null) passwordField.SetEnabled(!value);
        if (loginButton != null)
        {
            loginButton.SetEnabled(!value);
            loginButton.text = value ? "CONNECTING..." : "LOGIN";
        }
    }

    private void ShowStatus(string message, bool error)
    {
        if (statusLabel == null)
            return;

        statusLabel.text = message;
        statusLabel.EnableInClassList("status-error", error);
        statusLabel.style.display = DisplayStyle.Flex;
    }

    private void OnDestroy()
    {
        if (loginButton != null)
            loginButton.clicked -= Submit;
        if (panelRenderer != null)
            panelRenderer.UnregisterUIReloadCallback(OnUiReloaded);
    }
}
