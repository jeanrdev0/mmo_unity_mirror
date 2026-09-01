using MMO.Unity.Core.Protocol;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class CharacterCreateDebugGUI : MonoBehaviour
{
    private string characterName = string.Empty;
    private string status = "Enter a name for your character.";
    private bool waiting;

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

    private void OnGUI()
    {
        const float width = 440f;
        GUILayout.BeginArea(new Rect((Screen.width - width) * 0.5f, 50f, width, 260f), GUI.skin.box);
        GUILayout.Label("Character Create");
        GUILayout.Space(8f);
        GUILayout.Label("Name (3-16 letters or numbers)");
        characterName = GUILayout.TextField(characterName, 16);
        GUILayout.Space(12f);

        GUI.enabled = !waiting;
        if (GUILayout.Button("Create", GUILayout.Height(30f))) Create();
        if (GUILayout.Button("Back", GUILayout.Height(30f))) SceneManager.LoadScene("CharacterSelect");
        GUI.enabled = true;

        GUILayout.Space(10f);
        GUILayout.Label(status);
        GUILayout.EndArea();
    }

    private async void Create()
    {
        MMO_NetworkManager manager = MMO_NetworkManager.singleton;
        if (manager == null)
        {
            status = "Network manager is unavailable.";
            return;
        }

        waiting = true;
        status = "Creating character...";
        if (!await manager.CreateCharacterAsync(characterName))
        {
            waiting = false;
            status = "Could not send character creation.";
        }
    }

    private void OnCharacterCreateResult(CharacterCreateResultMessage result)
    {
        waiting = false;
        if (!result.Success)
        {
            status = result.Error ?? "Creation failed.";
            return;
        }

        SceneManager.LoadScene("CharacterSelect");
    }
}
