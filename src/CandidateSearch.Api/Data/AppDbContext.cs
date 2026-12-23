using CandidateSearch.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace CandidateSearch.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Candidate> Candidates => Set<Candidate>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // lower(text), so case-insensitive location matching lowers BOTH sides in
        // PostgreSQL and matches the functional index on lower(location).
        // PropagatesNullability: lower(x) is NULL only when x is NULL. Without it EF
        // cannot tell, and appends "OR (lower(col) IS NULL AND lower(@p) IS NULL)".
        b.HasDbFunction(typeof(PgFunctions).GetMethod(nameof(PgFunctions.Lower), [typeof(string)])!)
         .HasName("lower")
         .IsBuiltIn()
         .HasParameter("value").PropagatesNullability();

        var c = b.Entity<Candidate>();

        c.ToTable("candidates");
        c.HasKey(x => x.Id);

        c.Property(x => x.Id).HasColumnName("id");
        c.Property(x => x.TenantId).HasColumnName("tenant_id").IsRequired();
        c.Property(x => x.Email).HasColumnName("email").HasMaxLength(256).IsRequired();
        c.Property(x => x.PasswordHash).HasColumnName("password_hash").HasMaxLength(256).IsRequired();
        c.Property(x => x.Name).HasColumnName("name").HasMaxLength(200);
        c.Property(x => x.DateOfBirth).HasColumnName("date_of_birth");
        c.Property(x => x.Gender).HasColumnName("gender").HasMaxLength(32);
        c.Property(x => x.Location).HasColumnName("location").HasMaxLength(128);
        c.Property(x => x.Education).HasColumnName("education").HasMaxLength(64);
        c.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        c.Property(x => x.LastLoginAt).HasColumnName("last_login_at");

        // Email is unique PER TENANT, not globally: two tenants may legitimately
        // have the same person. This index is also what makes login's lookup fast.
        c.HasIndex(x => new { x.TenantId, x.Email })
         .IsUnique()
         .HasDatabaseName("ux_candidates_tenant_email");

        // Indexes the Task 4-10 filters will need. Added now so the Task 13
        // benchmark is not measuring sequential scans.
        c.HasIndex(x => new { x.TenantId, x.Education }).HasDatabaseName("ix_candidates_tenant_education");
        c.HasIndex(x => new { x.TenantId, x.Location }).HasDatabaseName("ix_candidates_tenant_location");
        // Search matches location as lower(location) = lower(@param), served by
        // ix_candidates_tenant_location_lower ON (tenant_id, lower(location)).
        // EF Core cannot model an expression index, so it is created in raw SQL
        // by the NormaliseVocabularyAndLowerLocationIndex migration.
        c.HasIndex(x => new { x.TenantId, x.DateOfBirth }).HasDatabaseName("ix_candidates_tenant_dob");
        c.HasIndex(x => new { x.TenantId, x.CreatedAt }).HasDatabaseName("ix_candidates_tenant_created_at");
        c.HasIndex(x => new { x.TenantId, x.LastLoginAt }).HasDatabaseName("ix_candidates_tenant_last_login_at");
        // sortBy=lastLoginAt desc is served by ix_candidates_tenant_last_login_sort
        // ON (tenant_id, (last_login_at IS NULL), last_login_at DESC): an
        // expression index, created in raw SQL by the LastLoginSortIndex migration.
    }
}
