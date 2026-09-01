using System.Collections.Generic;
using MMO.Unity.Core.Protocol;
using UnityEngine;

public sealed class CharacterSelectDebugGUI : MonoBehaviour
{
    private readonly List<CharacterInfoMessage> characters = new List<CharacterInfoMessage>();
    private string status = "Loading characters...";
    private bool waiting;

    private void OnEnable()
    {
        MMO_NetworkManager manager = MMO_NetworkManager.singleton;
        if (manager == null) return;
        manager.CharacterListResult += OnCharacterListResult;
        manager.CharacterSelectResult += OnCharacterSelectResult;
        RequestCharacters();
    }

    private void OnDisable()
    {
        MMO_NetworkManager manager = MMO_NetworkManager.singleton;
        if (manager == null) return;
        manager.CharacterListResult -= OnCharacterListResult;
        manager.CharacterSelectResult -= OnCharacterSelectResult;
    }

    private void OnGUI()
    {
        const float width = 440f;
        GUILayout.BeginArea(new Rect((Screen.width - width) * 0.5f, 50f, width, 500f), GUI.skin.box);
        GUILayout.Label("Character Select");
        GUILayout.Space(8f);

        if (characters.Count == 0) GUILayout.Label("No characters created.");
        foreach (CharacterInfoMessage character in characters)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"#{character.CharacterId}  {character.Name}", GUILayout.ExpandWidth(true));
            GUI.enabled = !waiting;
            if (GUILayout.Button("Select", GUILayout.Width(90f))) Select(character.CharacterId);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        GUILayout.Space(18f);
        GUI.enabled = !waiting;
        if (GUILayout.Button("Create New Character", GUILayout.Height(30f)))
            UnityEngine.SceneManagement.SceneManager.LoadScene("CharacterCreate");
        GUI.enabled = true;
        GUILayout.Space(10f);
        GUILayout.Label(status);
        GUILayout.EndArea();
    }

    private async void RequestCharacters()
    {
        waiting = true;
        if (!await MMO_NetworkManager.singleton.RequestCharactersAsync())
        {
            waiting = false;
            status = "Could not request characters.";
        }
    }

    private async void Select(long characterId)
    {
        waiting = true;
        status = "Selecting character...";
        if (!await MMO_NetworkManager.singleton.SelectCharacterAsync(characterId))
        {
            waiting = false;
            status = "Could not send character selection.";
        }
    }

    private void OnCharacterListResult(CharacterListResultMessage result)
    {
        waiting = false;
        characters.Clear();
        if (result.Success && result.Characters != null) characters.AddRange(result.Characters);
        status = result.Success ? $"{characters.Count} character(s)." : result.Error ?? "Could not load characters.";
    }

    private void OnCharacterSelectResult(CharacterSelectResultMessage result)
    {
        waiting = false;
        status = result.Success
            ? $"{result.Character.Name} selected. Connecting to World..."
            : result.Error ?? "Selection failed.";
    }
}
