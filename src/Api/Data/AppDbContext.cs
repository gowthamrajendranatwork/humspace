using Api.Accounts;
using Api.Games;
using Api.Movies;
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
    public DbSet<Movie> Movies => Set<Movie>();
    public DbSet<QueuedMovie> QueuedMovies => Set<QueuedMovie>();
    public DbSet<Game> Games => Set<Game>();
    public DbSet<Turn> Turns => Set<Turn>();
    public DbSet<TurnMovie> TurnMovies => Set<TurnMovie>();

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
            e.Property(r => r.DueAt).HasColumnName("due_at");
            e.Property(r => r.Language).HasColumnName("language").HasMaxLength(20).HasConversion<string>().HasDefaultValue(Language.Tamil);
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
            e.Property(p => p.OnBreak).HasColumnName("on_break");
            e.Property(p => p.Acts).HasColumnName("acts");
            e.Property(p => p.JoinedAt).HasColumnName("joined_at");
            e.Property(p => p.LeftAt).HasColumnName("left_at");
            e.HasOne<Room>().WithMany().HasForeignKey(p => p.RoomId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(p => new { p.RoomId, p.DeviceId }).IsUnique();
        });

        modelBuilder.Entity<Movie>(e =>
        {
            e.ToTable("movies");
            e.Property(m => m.Id).HasColumnName("id");
            e.Property(m => m.Title).HasColumnName("title").HasMaxLength(Movie.MaxTitle);
            e.Property(m => m.Letters).HasColumnName("letters").HasMaxLength(Movie.MaxTitle);
            e.Property(m => m.Year).HasColumnName("year");
            e.Property(m => m.Listed).HasColumnName("listed");
            e.Property(m => m.TimesTyped).HasColumnName("times_typed");
            e.Property(m => m.Language).HasColumnName("language").HasMaxLength(20).HasConversion<string>().HasDefaultValue(Language.Tamil);
            e.HasIndex(m => new { m.Title, m.Year }).IsUnique();
        });

        modelBuilder.Entity<QueuedMovie>(e =>
        {
            e.ToTable("queued_movies");
            e.Property(q => q.Id).HasColumnName("id");
            e.Property(q => q.RoomId).HasColumnName("room_id");
            e.Property(q => q.Team).HasColumnName("team").HasMaxLength(10).HasConversion<string>();
            e.Property(q => q.Language).HasColumnName("language").HasMaxLength(20).HasConversion<string>().HasDefaultValue(Language.Tamil);
            e.Property(q => q.PlayerId).HasColumnName("player_id");
            e.Property(q => q.MovieId).HasColumnName("movie_id");
            e.HasOne<Room>().WithMany().HasForeignKey(q => q.RoomId);
            e.HasOne<Player>().WithMany().HasForeignKey(q => q.PlayerId);
            e.HasOne<Movie>().WithMany().HasForeignKey(q => q.MovieId);
            e.HasIndex(q => new { q.RoomId, q.Team, q.MovieId }).IsUnique();
        });

        // Games outlive their room: without the room and the players they hold no names, and they show what a host used.
        modelBuilder.Entity<Game>(e =>
        {
            e.ToTable("games");
            e.Property(g => g.Id).HasColumnName("id");
            e.Property(g => g.RoomId).HasColumnName("room_id");
            e.Property(g => g.HostId).HasColumnName("host_id");
            e.Property(g => g.StartedAt).HasColumnName("started_at");
            e.Property(g => g.EndedAt).HasColumnName("ended_at");
            e.Property(g => g.Counted).HasColumnName("counted");
            e.Property(g => g.FirstTeam).HasColumnName("first_team").HasMaxLength(10).HasConversion<string>();
            e.Property(g => g.Rounds).HasColumnName("rounds");
            e.Property(g => g.Round).HasColumnName("round");
            e.Property(g => g.TurnsPerTeam).HasColumnName("turns_per_team");
            e.Property(g => g.TimersOff).HasColumnName("timers_off");
            e.HasOne<Room>().WithMany().HasForeignKey(g => g.RoomId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Account>().WithMany().HasForeignKey(g => g.HostId);
            e.HasIndex(g => g.RoomId).IsUnique().HasFilter("ended_at is null").HasDatabaseName("ix_games_one_running");
            e.HasIndex(g => new { g.HostId, g.StartedAt });
        });

        modelBuilder.Entity<Turn>(e =>
        {
            e.ToTable("turns");
            e.Property(t => t.Id).HasColumnName("id");
            e.Property(t => t.GameId).HasColumnName("game_id");
            e.Property(t => t.Number).HasColumnName("number");
            e.Property(t => t.Round).HasColumnName("round");
            e.Property(t => t.Team).HasColumnName("team").HasMaxLength(10).HasConversion<string>();
            e.Property(t => t.ActorId).HasColumnName("actor_id");
            e.Property(t => t.Seconds).HasColumnName("seconds");
            e.Property(t => t.StartedAt).HasColumnName("started_at");
            e.Property(t => t.UsedMs).HasColumnName("used_ms");
            e.Property(t => t.RunningSince).HasColumnName("running_since");
            e.Property(t => t.ClaimedAt).HasColumnName("claimed_at");
            e.Property(t => t.Swapped).HasColumnName("swapped");
            e.Property(t => t.FinishedAt).HasColumnName("finished_at");
            e.HasOne<Game>().WithMany().HasForeignKey(t => t.GameId);
            e.HasOne<Player>().WithMany().HasForeignKey(t => t.ActorId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(t => new { t.GameId, t.Number }).IsUnique();
        });

        modelBuilder.Entity<TurnMovie>(e =>
        {
            e.ToTable("turn_movies");
            e.Property(m => m.Id).HasColumnName("id");
            e.Property(m => m.RoomId).HasColumnName("room_id");
            e.Property(m => m.TurnId).HasColumnName("turn_id");
            e.Property(m => m.MovieId).HasColumnName("movie_id");
            e.Property(m => m.Title).HasColumnName("title").HasMaxLength(Movie.MaxTitle);
            e.Property(m => m.DealtAt).HasColumnName("dealt_at");
            e.Property(m => m.FromMs).HasColumnName("from_ms");
            e.Property(m => m.Result).HasColumnName("result").HasMaxLength(20).HasConversion<string>();
            e.Property(m => m.DecidedBy).HasColumnName("decided_by").HasMaxLength(20).HasConversion<string>();
            e.Property(m => m.Points).HasColumnName("points");
            e.Property(m => m.TookMs).HasColumnName("took_ms");
            e.HasOne<Room>().WithMany().HasForeignKey(m => m.RoomId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Turn>().WithMany().HasForeignKey(m => m.TurnId);
            e.HasOne<Movie>().WithMany().HasForeignKey(m => m.MovieId);
            e.HasIndex(m => new { m.RoomId, m.MovieId }).IsUnique(); // No movie twice in one evening.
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
