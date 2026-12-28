using Api.Notes;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<Note> Notes => Set<Note>();

    /// <summary>The keys that protect sign-in cookies. Anyone who can read them can sign in as anyone.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Note>(e =>
        {
            e.ToTable("notes");
            e.Property(n => n.Id).HasColumnName("id");
            e.Property(n => n.OwnerId).HasColumnName("owner_id").HasMaxLength(200);
            e.Property(n => n.Title).HasColumnName("title").HasMaxLength(Note.MaxTitle);
            e.Property(n => n.Body).HasColumnName("body").HasMaxLength(Note.MaxBody);
            e.Property(n => n.CreatedAt).HasColumnName("created_at");
            e.HasIndex(n => new { n.OwnerId, n.CreatedAt });
        });

        modelBuilder.Entity<DataProtectionKey>(e =>
        {
            e.ToTable("data_protection_keys");
            e.Property(k => k.Id).HasColumnName("id");
            e.Property(k => k.FriendlyName).HasColumnName("friendly_name");
            e.Property(k => k.Xml).HasColumnName("xml");
        });
    }
}
