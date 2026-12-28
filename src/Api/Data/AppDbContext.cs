using Api.Accounts;
using Api.Notes;
using Api.Rooms;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<Note> Notes => Set<Note>();

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<TesterCode> TesterCodes => Set<TesterCode>();
    public DbSet<TesterCodeUse> TesterCodeUses => Set<TesterCodeUse>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Player> Players => Set<Player>();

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

        modelBuilder.Entity<Account>(e =>
        {
            e.ToTable("accounts");
            e.Property(a => a.Id).HasColumnName("id");
            e.Property(a => a.Subject).HasColumnName("subject").HasMaxLength(200);
            e.Property(a => a.Name).HasColumnName("name").HasMaxLength(Account.MaxName);
            e.Property(a => a.Email).HasColumnName("email").HasMaxLength(Account.MaxEmail);
            e.Property(a => a.Kind).HasColumnName("kind").HasMaxLength(20).HasConversion<string>();
            e.Property(a => a.Disabled).HasColumnName("disabled");
            e.Property(a => a.CreatedAt).HasColumnName("created_at");
            e.HasIndex(a => a.Subject).IsUnique();
        });

        modelBuilder.Entity<TesterCode>(e =>
        {
            e.ToTable("tester_codes", t => t.HasCheckConstraint("ck_tester_codes_uses", "uses between 0 and max_uses"));
            e.Property(c => c.Id).HasColumnName("id");
            e.Property(c => c.Hash).HasColumnName("hash");
            e.Property(c => c.Label).HasColumnName("label").HasMaxLength(TesterCode.MaxLabel);
            e.Property(c => c.MaxUses).HasColumnName("max_uses");
            e.Property(c => c.Uses).HasColumnName("uses");
            e.Property(c => c.CreatedAt).HasColumnName("created_at");
            e.Property(c => c.ExpiresAt).HasColumnName("expires_at");
            e.HasIndex(c => c.Hash).IsUnique();
        });

        modelBuilder.Entity<TesterCodeUse>(e =>
        {
            e.ToTable("tester_code_uses");
            e.HasKey(u => new { u.CodeId, u.AccountId });
            e.Property(u => u.CodeId).HasColumnName("code_id");
            e.Property(u => u.AccountId).HasColumnName("account_id");
            e.Property(u => u.UsedAt).HasColumnName("used_at");
            e.HasOne<TesterCode>().WithMany().HasForeignKey(u => u.CodeId);
            e.HasOne<Account>().WithMany().HasForeignKey(u => u.AccountId);
        });

        modelBuilder.Entity<Room>(e =>
        {
            e.ToTable("rooms");
            e.Property(r => r.Id).HasColumnName("id");
            e.Property(r => r.HostId).HasColumnName("host_id");
            e.Property(r => r.Code).HasColumnName("code").HasMaxLength(Room.CodeLength);
            e.Property(r => r.OpenedAt).HasColumnName("opened_at");
            e.Property(r => r.ClosesAt).HasColumnName("closes_at");
            e.Property(r => r.ClosedAt).HasColumnName("closed_at");
            e.Property(r => r.Version).HasColumnName("version");
            e.HasOne<Account>().WithMany().HasForeignKey(r => r.HostId);
            e.HasIndex(r => r.Code).IsUnique().HasFilter("closed_at is null"); // An ended room's code can be used again.
            e.HasIndex(r => r.ClosesAt);
        });

        modelBuilder.Entity<Player>(e =>
        {
            e.ToTable("players");
            e.Property(p => p.Id).HasColumnName("id");
            e.Property(p => p.RoomId).HasColumnName("room_id");
            e.Property(p => p.DeviceId).HasColumnName("device_id");
            e.Property(p => p.Name).HasColumnName("name").HasMaxLength(Player.MaxName);
            e.Property(p => p.Team).HasColumnName("team").HasMaxLength(10).HasConversion<string>();
            e.Property(p => p.JoinedAt).HasColumnName("joined_at");
            e.Property(p => p.LeftAt).HasColumnName("left_at");
            e.HasOne<Room>().WithMany().HasForeignKey(p => p.RoomId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(p => new { p.RoomId, p.DeviceId }).IsUnique();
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
