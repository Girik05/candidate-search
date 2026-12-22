using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CandidateSearch.Api.Migrations
{
    /// <summary>
    /// Case-insensitive search, two ways:
    /// <list type="bullet">
    /// <item>education and gender are controlled vocabularies: existing rows are
    /// rewritten to canonical casing (the app now normalises on write), so
    /// search keeps exact matching and its plain indexes.</item>
    /// <item>location is free text: a functional index on lower(location) serves
    /// <c>lower(location) = lower(@param)</c>.</item>
    /// </list>
    /// The vocabulary lists are frozen here on purpose: a migration must do the
    /// same thing forever, even if CandidateVocabulary changes later.
    /// </summary>
    public partial class NormaliseVocabularyAndLowerLocationIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Values that match a canonical entry ignoring case and surrounding
            // whitespace are rewritten to it. Values that match nothing are left
            // as they are (there is no correct canonical form to guess).
            migrationBuilder.Sql("""
                UPDATE candidates AS c
                SET education = v.canonical
                FROM (VALUES ('High School'), ('Diploma'),
                             ('B.A'), ('B.Com'), ('B.Sc'), ('BBA'), ('BCA'), ('B.E'), ('B.Tech'),
                             ('M.A'), ('M.Com'), ('M.Sc'), ('MCA'), ('M.E'), ('M.Tech'), ('MBA'),
                             ('PhD')) AS v(canonical)
                WHERE lower(btrim(c.education)) = lower(v.canonical)
                  AND c.education IS DISTINCT FROM v.canonical;
                """);

            migrationBuilder.Sql("""
                UPDATE candidates AS c
                SET gender = v.canonical
                FROM (VALUES ('Female'), ('Male'), ('Non-binary'), ('Other'), ('Prefer not to say'))
                     AS v(canonical)
                WHERE lower(btrim(c.gender)) = lower(v.canonical)
                  AND c.gender IS DISTINCT FROM v.canonical;
                """);

            // Not modelled by EF Core (it cannot express an expression index), so
            // raw SQL. Matches the search predicate lower(location) = lower(@p).
            migrationBuilder.Sql(
                "CREATE INDEX ix_candidates_tenant_location_lower ON candidates (tenant_id, lower(location));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_candidates_tenant_location_lower;");
            // The casing normalisation is deliberately not reversed: the original
            // casings were not recorded, and canonical values are valid either way.
        }
    }
}
