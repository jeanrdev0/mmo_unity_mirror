using Microsoft.EntityFrameworkCore;
using MMO.MasterServer.Data.Entities;

namespace MMO.MasterServer.Data;

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(
        DbContextOptions<MmoDbContext> options,
        CancellationToken cancellationToken = default)
    {
        await using MmoDbContext database = new(options);
        await database.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        await SeedAdminAsync(database, cancellationToken).ConfigureAwait(false);
    }

    private static async Task SeedAdminAsync(MmoDbContext database, CancellationToken cancellationToken)
    {
        string password = Environment.GetEnvironmentVariable("MMO_SEED_ADMIN_PASSWORD") ?? "admin";

        const string normalizedUsername = "ADMIN";
        if (await database.Accounts.AnyAsync(
                account => account.UsernameNormalized == normalizedUsername,
                cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        database.Accounts.Add(new Account
        {
            Username = "admin",
            UsernameNormalized = normalizedUsername,
            Password = BCrypt.Net.BCrypt.HashPassword(password, workFactor: 12),
            CreatedAt = DateTime.UtcNow
        });

        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        Console.WriteLine("[Master/Database] Development admin account created.");
    }
}
