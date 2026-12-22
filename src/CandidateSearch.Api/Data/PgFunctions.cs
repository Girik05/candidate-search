namespace CandidateSearch.Api.Data;

/// <summary>
/// PostgreSQL built-ins mapped as EF Core database functions (see AppDbContext).
/// They exist so the call is sent to the database: EF never evaluates a mapped
/// DB function in .NET, whereas <c>someLocal.ToLower()</c> would be computed in
/// .NET (with the current culture) and sent as an already-lowered parameter.
/// </summary>
public static class PgFunctions
{
    /// <summary>PostgreSQL <c>lower(text)</c>.</summary>
    public static string Lower(string value) =>
        throw new NotSupportedException("PgFunctions.Lower is only for use inside EF Core queries.");
}
