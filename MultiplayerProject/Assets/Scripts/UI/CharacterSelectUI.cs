using System.Collections.Generic;
using MMO.Unity.Core.Protocol;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

public sealed class CharacterSelectUI : MonoBehaviour
{
    [SerializeField] private PanelRenderer panelRenderer;

    private readonly List<CharacterInfoMessage> characters = new();
    private readonly List<Button> characterCards = new();

    private VisualElement characterList;
    private Label emptyState;
    private Label statusLabel;
    private Button createButton;
    private Button startButton;
    private long? selectedCharacterId;
    private bool waiting;
    private string currentStatus = "Loading characters...";
    private bool currentStatusIsError;

    private void Awake()
    {
        panelRenderer = panelRenderer != null ? panelRenderer : GetComponent<PanelRenderer>();
        if (panelRenderer == null)
        {
            Debug.LogError("PanelRenderer was not found in the CharacterSelect scene.");
            return;
        }

        panelRenderer.RegisterUIReloadCallback(OnUiReloaded);
    }

    private void OnEnable()
    {
        MMO_NetworkManager manager = MMO_NetworkManager.singleton;
        if (manager != null)
        {
            manager.CharacterListResult += OnCharacterListResult;
            manager.CharacterSelectResult += OnCharacterSelectResult;
        }

        RequestCharacters();
    }

    private void OnDisable()
    {
        MMO_NetworkManager manager = MMO_NetworkManager.singleton;
        if (manager != null)
        {
            manager.CharacterListResult -= OnCharacterListResult;
            manager.CharacterSelectResult -= OnCharacterSelectResult;
        }
    }

    private void OnUiReloaded(PanelRenderer _, VisualElement rootElement)
    {
        characterList = rootElement.Q<VisualElement>("character-list");
        emptyState = rootElement.Q<Label>("empty-state");
        statusLabel = rootElement.Q<Label>("character-status");
        createButton = rootElement.Q<Button>("create-character-button");
        startButton = rootElement.Q<Button>("start-button");

        if (characterList == null || emptyState == null || statusLabel == null ||
            createButton == null || startButton == null)
        {
            Debug.LogError("CharacterSelectTemplate.uxml does not contain all required elements.");
            return;
        }

        createButton.clicked += OpenCharacterCreate;
        startButton.clicked += EnterWorld;
        RenderCharacters();
        SetWaiting(waiting);
        ShowStatus(currentStatus, currentStatusIsError);
    }

    private async void RequestCharacters()
    {
        MMO_NetworkManager manager = MMO_NetworkManager.singleton;
        if (manager == null || !manager.IsGatewayConnected)
        {
            SetWaiting(false);
            ShowStatus("The server connection is unavailable.", true);
            return;
        }

        SetWaiting(true);
        ShowStatus("Loading characters...", false);
        if (!await manager.RequestCharactersAsync())
        {
            SetWaiting(false);
            ShowStatus("Could not load characters. The server is unavailable.", true);
        }
    }

    private async void EnterWorld()
    {
        if (waiting || !selectedCharacterId.HasValue)
            return;

        MMO_NetworkManager manager = MMO_NetworkManager.singleton;
        if (manager == null || !manager.IsGatewayConnected)
        {
            ShowStatus("The server connection is unavailable.", true);
            return;
        }

        SetWaiting(true);
        ShowStatus("Entering the world...", false);
        if (!await manager.SelectCharacterAsync(selectedCharacterId.Value))
        {
            SetWaiting(false);
            ShowStatus("Could not select the character. The server is unavailable.", true);
        }
    }

    private void OnCharacterListResult(CharacterListResultMessage result)
    {
        SetWaiting(false);

        if (!result.Success)
        {
            characters.Clear();
            selectedCharacterId = null;
            RenderCharacters();
            ShowStatus(result.Error ?? "Could not load characters.", true);
            return;
        }

        characters.Clear();
        if (result.Characters != null)
            characters.AddRange(result.Characters);

        EnsureValidSelection();
        RenderCharacters();
        ShowStatus(characters.Count == 0 ? "Create your first character to begin." : string.Empty, false);
    }

    private void OnCharacterSelectResult(CharacterSelectResultMessage result)
    {
        if (result.Success)
        {
            ShowStatus("Connecting to the world...", false);
            return;
        }

        SetWaiting(false);
        ShowStatus(result.Error ?? "Could not enter the world.", true);
    }

    private void EnsureValidSelection()
    {
        if (characters.Count == 0)
        {
            selectedCharacterId = null;
            return;
        }

        if (!selectedCharacterId.HasValue || FindCharacter(selectedCharacterId.Value) == null)
            selectedCharacterId = characters[0].CharacterId;
    }

    private void SelectForPreview(CharacterInfoMessage character)
    {
        if (waiting)
            return;

        selectedCharacterId = character.CharacterId;
        UpdateCardSelection();
        UpdateStartButton();
    }

    private void RenderCharacters()
    {
        if (characterList == null || emptyState == null)
            return;

        EnsureValidSelection();
        characterList.Clear();
        characterCards.Clear();
        emptyState.style.display = characters.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;

        foreach (CharacterInfoMessage character in characters)
        {
            Button card = new Button(() => SelectForPreview(character)) { text = string.Empty };
            card.AddToClassList("character-card");
            card.userData = character.CharacterId;

            Label avatar = new Label(GetInitial(character.Name));
            avatar.AddToClassList("character-avatar");
            card.Add(avatar);

            VisualElement details = new VisualElement();
            details.AddToClassList("character-details");

            Label name = new Label(GetDisplayName(character));
            name.AddToClassList("character-name");
            details.Add(name);

            Label identifier = new Label($"Character #{character.CharacterId}");
            identifier.AddToClassList("character-id");
            details.Add(identifier);
            card.Add(details);

            Label marker = new Label(">");
            marker.AddToClassList("selection-marker");
            card.Add(marker);

            card.SetEnabled(!waiting);
            characterCards.Add(card);
            characterList.Add(card);
        }

        UpdateCardSelection();
        UpdateStartButton();
    }

    private void UpdateCardSelection()
    {
        foreach (Button card in characterCards)
        {
            bool selected = selectedCharacterId.HasValue &&
                card.userData is long characterId && characterId == selectedCharacterId.Value;
            card.EnableInClassList("character-card-selected", selected);
        }
    }

    private void UpdateStartButton()
    {
        CharacterInfoMessage selected = selectedCharacterId.HasValue
            ? FindCharacter(selectedCharacterId.Value)
            : null;

        if (startButton != null)
            startButton.SetEnabled(!waiting && selected != null);
    }

    private CharacterInfoMessage FindCharacter(long characterId)
    {
        foreach (CharacterInfoMessage character in characters)
        {
            if (character.CharacterId == characterId)
                return character;
        }

        return null;
    }

    private static string GetDisplayName(CharacterInfoMessage character)
    {
        return string.IsNullOrWhiteSpace(character.Name) ? "Unnamed character" : character.Name;
    }

    private static string GetInitial(string characterName)
    {
        return string.IsNullOrWhiteSpace(characterName)
            ? "?"
            : char.ToUpperInvariant(characterName.Trim()[0]).ToString();
    }

    private void OpenCharacterCreate()
    {
        if (!waiting)
            SceneManager.LoadScene("CharacterCreate");
    }

    private void SetWaiting(bool value)
    {
        waiting = value;
        if (createButton != null)
            createButton.SetEnabled(!value);
        if (startButton != null)
        {
            startButton.text = value ? "CONNECTING..." : "PLAY";
            startButton.SetEnabled(!value && selectedCharacterId.HasValue);
        }

        foreach (Button card in characterCards)
            card.SetEnabled(!value);
    }

    private void ShowStatus(string message, bool error)
    {
        currentStatus = message ?? string.Empty;
        currentStatusIsError = error;

        if (statusLabel == null)
            return;

        statusLabel.text = currentStatus;
        statusLabel.EnableInClassList("status-error", error);
        statusLabel.style.display = string.IsNullOrEmpty(currentStatus) ? DisplayStyle.None : DisplayStyle.Flex;
    }

    private void OnDestroy()
    {
        if (createButton != null)
            createButton.clicked -= OpenCharacterCreate;
        if (startButton != null)
            startButton.clicked -= EnterWorld;
        if (panelRenderer != null)
            panelRenderer.UnregisterUIReloadCallback(OnUiReloaded);
    }
}
