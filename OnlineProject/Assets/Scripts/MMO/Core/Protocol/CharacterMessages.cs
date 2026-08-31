using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace MMO.Unity.Core.Protocol
{
    [Serializable]
    public sealed class CharacterInfoMessage
    {
        [JsonProperty("characterId")] public long CharacterId;
        [JsonProperty("name")] public string Name;
    }

    [Serializable]
    public sealed class CharacterListRequestMessage { }

    [Serializable]
    public sealed class CharacterListResultMessage
    {
        [JsonProperty("success")] public bool Success;
        [JsonProperty("error")] public string Error;
        [JsonProperty("characters")] public List<CharacterInfoMessage> Characters = new List<CharacterInfoMessage>();
    }

    [Serializable]
    public sealed class CharacterCreateRequestMessage { [JsonProperty("name")] public string Name; }

    [Serializable]
    public sealed class CharacterCreateResultMessage
    {
        [JsonProperty("success")] public bool Success;
        [JsonProperty("error")] public string Error;
        [JsonProperty("character")] public CharacterInfoMessage Character;
    }

    [Serializable]
    public sealed class CharacterSelectRequestMessage { [JsonProperty("characterId")] public long CharacterId; }

    [Serializable]
    public sealed class CharacterSelectResultMessage
    {
        [JsonProperty("success")] public bool Success;
        [JsonProperty("error")] public string Error;
        [JsonProperty("character")] public CharacterInfoMessage Character;
    }
}
