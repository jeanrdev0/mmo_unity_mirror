namespace MMO.MasterServer.Data.Entities;

public sealed class Character
{
    public long Id { get; set; }
    public long AccountId { get; set; }
    public required string Name { get; set; }
    public required string NameNormalized { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
    public Account Account { get; set; } = null!;
}
