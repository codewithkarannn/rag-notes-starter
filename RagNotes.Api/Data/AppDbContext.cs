using Microsoft.EntityFrameworkCore;

namespace RagNotes.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<StoredDocument> Documents => Set<StoredDocument>();
    public DbSet<UserQuota> UserQuotas => Set<UserQuota>();
    
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserQuota>()
            .HasKey(q => new { q.ClientKey, q.UsageDate });
    }
}

public class StoredDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string FileName { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public int ChunkCount { get; set; }
    public string RawContent { get; set; } = string.Empty;
    public DateTime UploadedAtUtc { get; set; } = DateTime.UtcNow;
}

public class UserQuota
{
    public string ClientKey { get; set; } = string.Empty; // Client IP or UserId
    public DateOnly UsageDate { get; set; }
    public int QuestionsAsked { get; set; }
}