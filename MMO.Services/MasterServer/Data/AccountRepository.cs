using Microsoft.EntityFrameworkCore;
using MMO.MasterServer.Data.Entities;

namespace MMO.MasterServer.Data;

public sealed class AccountRepository(DbContextOptions<MmoDbContext> options)
{
    public async Task<Account?> ValidateCredentialsAsync(
        string username,
        string password,
        CancellationToken cancellationToken = default)
    {
        string normalizedUsername = username.Trim().ToUpperInvariant();
        if (normalizedUsername.Length == 0 || string.IsNullOrEmpty(password)) return null;

        await using MmoDbContext database = new(options);
        Account? account = await database.Accounts
            .AsNoTracking()
            .SingleOrDefaultAsync(
                candidate => candidate.UsernameNormalized == normalizedUsername,
                cancellationToken)
            .ConfigureAwait(false);

        if (account is null) return null;

        try
        {
            return BCrypt.Net.BCrypt.Verify(password, account.Password) ? account : null;
        }
        catch (BCrypt.Net.SaltParseException)
        {
            Console.Error.WriteLine($"[Master/Database] Account {account.Id} contains an invalid password hash.");
            return null;
        }
    }

    public async Task<List<Character>> GetCharactersAsync(long accountId)
    {
        await using MmoDbContext database = new(options);
        return await database.Characters.AsNoTracking()
            .Where(character => character.AccountId == accountId && character.DeletedAt == null)
            .OrderBy(character => character.Id)
            .ToListAsync()
            .ConfigureAwait(false);
    }

    public async Task<(Character? Character, bool NameTaken)> CreateCharacterAsync(long accountId, string name)
    {
        string trimmedName = name.Trim();
        string normalizedName = trimmedName.ToUpperInvariant();

        await using MmoDbContext database = new(options);
        if (await database.Characters.AnyAsync(
                character => character.NameNormalized == normalizedName && character.DeletedAt == null)
            .ConfigureAwait(false))
            return (null, true);

        Character character = new()
        {
            AccountId = accountId,
            Name = trimmedName,
            NameNormalized = normalizedName,
            CreatedAt = DateTime.UtcNow
        };

        database.Characters.Add(character);
        try
        {
            await database.SaveChangesAsync().ConfigureAwait(false);
            return (character, false);
        }
        catch (DbUpdateException)
        {
            return (null, true);
        }
    }

    public async Task<Character?> GetCharacterAsync(long accountId, long characterId)
    {
        await using MmoDbContext database = new(options);
        return await database.Characters.AsNoTracking()
            .SingleOrDefaultAsync(
                character => character.AccountId == accountId &&
                             character.Id == characterId &&
                             character.DeletedAt == null)
            .ConfigureAwait(false);
    }

    public async Task<CharacterDeleteOutcome> DeleteCharacterAsync(
        long accountId,
        long characterId,
        string confirmationName)
    {
        string normalizedName = confirmationName.Trim().ToUpperInvariant();
        await using MmoDbContext database = new(options);
        Character? character = await database.Characters
            .SingleOrDefaultAsync(
                candidate => candidate.AccountId == accountId &&
                             candidate.Id == characterId &&
                             candidate.DeletedAt == null)
            .ConfigureAwait(false);

        if (character is null)
            return CharacterDeleteOutcome.NotFound;
        if (!string.Equals(character.NameNormalized, normalizedName, StringComparison.Ordinal))
            return CharacterDeleteOutcome.NameMismatch;

        character.DeletedAt = DateTime.UtcNow;
        await database.SaveChangesAsync().ConfigureAwait(false);
        return CharacterDeleteOutcome.Deleted;
    }
}

public enum CharacterDeleteOutcome
{
    Deleted,
    NotFound,
    NameMismatch
}
