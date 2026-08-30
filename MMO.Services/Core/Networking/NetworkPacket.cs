using System.Text.Json;

namespace MMO.Core.Networking;

public sealed class NetworkPacket
{
    public string Type { get; set; } = string.Empty;
    public string? RequestId { get; set; }
    public JsonElement Data { get; set; }
}
