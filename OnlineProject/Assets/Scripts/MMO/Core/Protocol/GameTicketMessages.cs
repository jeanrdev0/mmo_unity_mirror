using Newtonsoft.Json;

namespace MMO.Unity.Core.Protocol
{
    public sealed class GameTicketValidateRequestMessage
    {
        [JsonProperty("requestId")] public string RequestId;
        [JsonProperty("ticket")] public string Ticket;
    }

    public sealed class GameTicketValidateResultMessage
    {
        [JsonProperty("requestId")] public string RequestId;
        [JsonProperty("success")] public bool Success;
        [JsonProperty("error")] public string Error;
        [JsonProperty("accountId")] public long AccountId;
        [JsonProperty("characterId")] public long CharacterId;
        [JsonProperty("characterName")] public string CharacterName;
    }
}
