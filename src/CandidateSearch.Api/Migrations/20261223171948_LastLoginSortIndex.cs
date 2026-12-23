using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CandidateSearch.Api.Migrations
{
    /// <summary>
    /// Serves <c>sortBy=lastLoginAt&amp;sortOrder=desc</c> from an index. Task 13
    /// found it was the slowest scenario: every request sorted the whole tenant.
    /// <para>
    /// CandidateSort expresses "NULLs last" as an extra sort key, so EF Core
    /// generates <c>WHERE c.tenant_id = @t … ORDER BY c.last_login_at IS NULL,
    /// c.last_login_at DESC, c.id</c>. The index has exactly the first three keys.
    /// PostgreSQL does not treat a plain <c>(tenant_id, last_login_at DESC NULLS LAST)</c>
    /// index as the same ordering as the <c>IS NULL</c> key, so it would go unused.
    /// </para>
    /// <para>
    /// <c>id</c> is deliberately NOT a key. The planner finishes the tie-break with
    /// an Incremental Sort over the presorted keys, the same way
    /// ix_candidates_tenant_created_at serves the default sort. An index that also
    /// contained <c>id</c> was measured first (benchmark/results/last-login-index-attempt1-with-id).
    /// With it, the planner switched the search's COUNT (<c>tenant_id = @t AND id &lt;&gt; @caller</c>)
    /// from a parallel seq scan to a slower parallel index-only scan of that index,
    /// which made every unfiltered search slower.
    /// </para>
    /// It serves the descending sort only. EF Core cannot model an expression
    /// index, so this is raw SQL.
    /// </summary>
    public partial class LastLoginSortIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "CREATE INDEX ix_candidates_tenant_last_login_sort ON candidates (tenant_id, (last_login_at IS NULL), last_login_at DESC);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_candidates_tenant_last_login_sort;");
        }
    }
}
