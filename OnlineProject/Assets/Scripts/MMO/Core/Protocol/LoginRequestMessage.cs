using Newtonsoft.Json;

namespace MMO.Unity.Core.Protocol
{
    public sealed class LoginRequestMessage
    {
        [JsonProperty("username")] public string Username { get; set; } = string.Empty;
        [JsonProperty("password")] public string Password { get; set; } = string.Empty;
    }
}
