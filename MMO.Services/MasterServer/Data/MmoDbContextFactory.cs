using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MMO.MasterServer.Data;

public sealed class MmoDbContextFactory : IDesignTimeDbContextFactory<MmoDbContext>
{
    public MmoDbContext CreateDbContext(string[] args)
    {
        DatabaseConfiguration.LoadLocalEnvironment();
        DbContextOptions<MmoDbContext> options = new DbContextOptionsBuilder<MmoDbContext>()
            .UseNpgsql(DatabaseConfiguration.GetConnectionString())
            .Options;

        return new MmoDbContext(options);
    }
}
