using Microsoft.EntityFrameworkCore;
using MMO.MasterServer.Data.Entities;

namespace MMO.MasterServer.Data;

public sealed class MmoDbContext(DbContextOptions<MmoDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Character> Characters => Set<Character>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Account>(entity =>
        {
            entity.ToTable("accounts");
            entity.HasKey(account => account.Id);
            entity.Property(account => account.Id).HasColumnName("id");
            entity.Property(account => account.Username).HasColumnName("username").HasMaxLength(32).IsRequired();
            entity.Property(account => account.UsernameNormalized).HasColumnName("username_normalized").HasMaxLength(32).IsRequired();
            entity.Property(account => account.Password).HasColumnName("password").HasMaxLength(255).IsRequired();
            entity.Property(account => account.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.HasIndex(account => account.UsernameNormalized).IsUnique();
        });

        modelBuilder.Entity<Character>(entity =>
        {
            entity.ToTable("characters");
            entity.HasKey(character => character.Id);
            entity.Property(character => character.Id).HasColumnName("id");
            entity.Property(character => character.AccountId).HasColumnName("account_id");
            entity.Property(character => character.Name).HasColumnName("name").HasMaxLength(32).IsRequired();
            entity.Property(character => character.NameNormalized).HasColumnName("name_normalized").HasMaxLength(32).IsRequired();
            entity.Property(character => character.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(character => character.DeletedAt).HasColumnName("deleted_at");
            entity.HasIndex(character => character.NameNormalized)
                .IsUnique()
                .HasFilter("deleted_at IS NULL");
            entity.HasIndex(character => character.AccountId);
            entity.HasOne(character => character.Account)
                .WithMany(account => account.Characters)
                .HasForeignKey(character => character.AccountId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
