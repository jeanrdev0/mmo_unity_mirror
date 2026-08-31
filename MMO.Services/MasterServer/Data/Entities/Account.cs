namespace MMO.MasterServer.Data.Entities;

public sealed class Account
{
    public long Id { get; set; }
    public required string Username { get; set; }
    public required string UsernameNormalized { get; set; }

    // Despite the column name, this value is always a bcrypt hash, never plain text.
    public required string Password { get; set; }

    public DateTime CreatedAt { get; set; }
    public ICollection<Character> Characters { get; set; } = [];
}
