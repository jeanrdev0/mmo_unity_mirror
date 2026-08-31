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
}
