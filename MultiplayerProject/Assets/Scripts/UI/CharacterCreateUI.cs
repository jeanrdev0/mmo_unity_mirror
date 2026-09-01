using MMO.Unity.Core.Protocol;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public sealed class CharacterCreateUI : MonoBehaviour
{
    [SerializeField] private PanelRenderer panelRenderer;

    private TextField characterNameField;
    private Button createButton;
    private Button backButton;
    private Label statusLabel;
    private bool waiting;

    private void Awake()
    {
        panelRenderer = panelRenderer != null ? panelRenderer : GetComponent<PanelRenderer>();
        if (panelRenderer == null)
        {
            Debug.LogError("PanelRenderer was not found in the CharacterCreate scene.");
            return;
        }

        panelRenderer.RegisterUIReloadCallback(OnUiReloaded);
    }

    private void OnEnable()
    {
        if (MMO_NetworkManager.singleton != null)
            MMO_NetworkManager.singleton.CharacterCreateResult += OnCharacterCreateResult;
    }

    private void OnDisable()
    {
        if (MMO_NetworkManager.singleton != null)
            MMO_NetworkManager.singleton.CharacterCreateResult -= OnCharacterCreateResult;
    }

    private void OnUiReloaded(PanelRenderer _, VisualElement rootElement)
    {
        characterNameField = rootElement.Q<TextField>("character-name-field");
        createButton = rootElement.Q<Button>("create-button");
        backButton = rootElement.Q<Button>("back-button");
        statusLabel = rootElement.Q<Label>("create-status");

        if (characterNameField == null || createButton == null || backButton == null || statusLabel == null)
        {
            Debug.LogError("CharacterCreateTemplate.uxml does not contain all required elements.");
            return;
        }

        createButton.clicked += Submit;
        backButton.clicked += GoBack;
        characterNameField.RegisterCallback<KeyDownEvent>(OnFieldKeyDown);
        SetWaiting(waiting);
        characterNameField.Focus();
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
        if (waiting || characterNameField == null)
            return;

        string characterName = characterNameField.value.Trim();
        if (characterName.Length < 3 || characterName.Length > 16)
        {
            ShowStatus("The name must contain between 3 and 16 characters.", true);
            return;
        }

        MMO_NetworkManager manager = MMO_NetworkManager.singleton;
        if (manager == null || !manager.IsGatewayConnected)
        {
            ShowStatus("The server connection is unavailable.", true);
            return;
        }

        SetWaiting(true);
        ShowStatus("Creating character...", false);
        if (!await manager.CreateCharacterAsync(characterName))
        {
            SetWaiting(false);
            ShowStatus("Could not create the character. The server is unavailable.", true);
        }
    }

    private void OnCharacterCreateResult(CharacterCreateResultMessage result)
    {
        SetWaiting(false);
        if (!result.Success)
        {
            ShowStatus(result.Error ?? "Could not create the character.", true);
            return;
        }

        SceneManager.LoadScene("CharacterSelect");
    }

    private void GoBack()
    {
        if (!waiting)
            SceneManager.LoadScene("CharacterSelect");
    }

    private void SetWaiting(bool value)
    {
        waiting = value;
        if (characterNameField != null) characterNameField.SetEnabled(!value);
        if (backButton != null) backButton.SetEnabled(!value);
        if (createButton != null)
        {
            createButton.SetEnabled(!value);
            createButton.text = value ? "CREATING..." : "CREATE";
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
        if (createButton != null)
            createButton.clicked -= Submit;
        if (backButton != null)
            backButton.clicked -= GoBack;
        if (panelRenderer != null)
            panelRenderer.UnregisterUIReloadCallback(OnUiReloaded);
    }
}
