using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public class Init : MonoBehaviour
{
    [SerializeField] private MMO_NetworkManager networkManagerPrefab;
    [SerializeField] private PanelRenderer panelRenderer;

    private Label errorMessage;
    private VisualElement loadingContainer;
    private VisualElement errorContainer;
    private Button closeButton;
    private bool loading = true;
    private string currentError;

    private void Awake()
    {
        panelRenderer = panelRenderer != null ? panelRenderer : FindAnyObjectByType<PanelRenderer>();
        if (panelRenderer == null)
        {
            Debug.LogError("PanelRenderer was not found in the Init scene.");
            return;
        }

        panelRenderer.RegisterUIReloadCallback(OnUiReloaded);
    }

    private IEnumerator Start()
    {
        ShowLoading();

        MMO_NetworkManager manager = MMO_NetworkManager.singleton;
        if (manager == null)
        {
            if (networkManagerPrefab == null)
            {
                Debug.LogError("NetworkManager prefab is not assigned to Init.");
                ShowError("The game could not be initialized. Please restart and try again.");
                yield break;
            }
            manager = Instantiate(networkManagerPrefab);
        }

        if (manager.StartupMode == MMO_NetworkManager.RuntimeMode.World)
        {
            _ = manager.StartWorldAsync();
            yield break;
        }

        if (manager.StartupMode == MMO_NetworkManager.RuntimeMode.Instance)
        {
            _ = manager.StartInstanceAsync();
            yield break;
        }

        _ = manager.ConnectGatewayAsync();
        while (!manager.GatewayConnectionFinished) yield return null;
        if (manager.IsGatewayReady)
        {
            SceneManager.LoadScene("Login");
            yield break;
        }

        ShowError(manager.GatewayStatus);
    }

    private void OnUiReloaded(PanelRenderer _, VisualElement rootElement)
    {
        loadingContainer = rootElement.Q<VisualElement>("loading-container");
        errorContainer = rootElement.Q<VisualElement>("error-container");
        errorMessage = rootElement.Q<Label>("error-message");
        closeButton = rootElement.Q<Button>("close-button");

        if (loadingContainer == null || errorContainer == null ||
            errorMessage == null || closeButton == null)
        {
            Debug.LogError("InitTemplate.uxml does not contain all required elements.");
            return;
        }

        closeButton.clicked += CloseGame;
        ApplyViewState();
    }

    private void ShowLoading()
    {
        loading = true;
        currentError = null;
        ApplyViewState();
    }

    private void ShowError(string message)
    {
        loading = false;
        currentError = string.IsNullOrWhiteSpace(message)
            ? "The server is unavailable. Please restart the game and try again."
            : message;
        ApplyViewState();
    }

    private void ApplyViewState()
    {
        if (loadingContainer == null || errorContainer == null)
            return;

        loadingContainer.style.display = loading ? DisplayStyle.Flex : DisplayStyle.None;
        errorContainer.style.display = loading ? DisplayStyle.None : DisplayStyle.Flex;
        if (!loading && errorMessage != null)
            errorMessage.text = currentError;
    }

    private void OnDestroy()
    {
        if (closeButton != null)
            closeButton.clicked -= CloseGame;
        if (panelRenderer != null)
            panelRenderer.UnregisterUIReloadCallback(OnUiReloaded);
    }

    private static void CloseGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
