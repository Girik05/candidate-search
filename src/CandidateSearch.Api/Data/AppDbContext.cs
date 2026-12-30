using CandidateSearch.Api.Domain;
using CandidateSearch.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace CandidateSearch.Api.Data;

public class AppDbContext : DbContext
{
    /// <summary>Tenant ids start at 1, so with no tenant the filter matches no row.</summary>
    public const int NoTenant = 0;

    /// <summary>The name of the global tenant filter on Candidate.</summary>
    public const string TenantFilter = "Tenant";

    private readonly ITenantContext _tenant;

    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant) : base(options)
    {
        _tenant = tenant;
    }

    public DbSet<Candidate> Candidates => Set<Candidate>();
    public DbSet<Tenant> Tenants => Set<Tenant>();

    // Read by the global query filter. Because it is a member of the context,
    // EF Core turns it into a SQL parameter evaluated per query, per context
    // instance (one per request); it is never baked into the cached model.
    private int CurrentTenantId => _tenant.TenantId ?? NoTenant;

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnforceTenantOnWrites();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnforceTenantOnWrites();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// The write-side half of the isolation: the query filter stops reading
    /// another tenant's rows, this stops writing them. A new candidate without
    /// a tenant gets the current one; any insert, update or delete of a row in
    /// a different tenant, or a change to tenant_id, is refused outright.
    /// </summary>
    private void EnforceTenantOnWrites()
    {
        foreach (var entry in ChangeTracker.Entries<Candidate>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;

            var current = _tenant.TenantId
                ?? throw new InvalidOperationException("Refusing a candidate write with no tenant in context.");

            if (entry.State == EntityState.Added && entry.Entity.TenantId == NoTenant)
                entry.Entity.TenantId = current;

            var tenantProperty = entry.Property(c => c.TenantId);
            var owner = entry.State == EntityState.Added ? entry.Entity.TenantId : tenantProperty.OriginalValue;
            if (owner != current || entry.Entity.TenantId != current)
                throw new InvalidOperationException(
                    $"Refusing a cross-tenant write: row tenant {owner}, tenant being written {entry.Entity.TenantId}, request tenant {current}.");
        }
    }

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

        var t = b.Entity<Tenant>();
        t.ToTable("tenants");
        t.HasKey(x => x.Id);
        t.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        t.Property(x => x.Slug).HasColumnName("slug").HasMaxLength(63).IsRequired();
        t.Property(x => x.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        t.Property(x => x.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()");
        t.HasIndex(x => x.Slug).IsUnique().HasDatabaseName("ux_tenants_slug");

        var c = b.Entity<Candidate>();

        c.ToTable("candidates");

        // THE isolation rule: every query on candidates gets
        // "WHERE tenant_id = <current tenant>" appended by EF Core, whether or
        // not the query mentions tenants. Relying on each query to remember its
        // own WHERE is how leaks happen. Nothing opts out of it (RUNBOOK §3 has the grep).
        c.HasQueryFilter(TenantFilter, x => x.TenantId == CurrentTenantId);

        // Every candidate belongs to an existing tenant. No cascade: deleting a
        // tenant that still has candidates is refused, never silently mass-deletes.
        c.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId)
         .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_candidates_tenants");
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
