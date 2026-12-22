using CandidateSearch.Api.Domain;

namespace CandidateSearch.Api.Features.Candidates;

/// <summary>
/// Search filters as IQueryable compositions. Each one only adds a Where to the
/// expression tree; nothing here executes a query. Each filter is applied only
/// when its parameter is supplied.
/// </summary>
public static class CandidateSearchFilters
{
    /// <summary>
    /// Age filters, translated to date_of_birth ranges. The boundary dates are
    /// computed HERE, in C#, and the column is compared against them as
    /// parameters, so the SQL is a plain range on date_of_birth that
    /// ix_candidates_tenant_dob can serve. Calling AddYears or computing an age
    /// inside the lambda would either fail to translate or wrap the column in a
    /// function and defeat the index.
    /// A NULL date_of_birth never satisfies a comparison in SQL, so a candidate
    /// with no date of birth never matches an age filter.
    /// </summary>
    public static IQueryable<Candidate> WhereAge(
        this IQueryable<Candidate> q, int? minAge, int? maxAge, DateOnly today)
    {
        if (minAge is int min)
        {
            // Has had their min-th birthday on or before today.
            var bornOnOrBefore = today.AddYears(-min);
            q = q.Where(c => c.DateOfBirth <= bornOnOrBefore);
        }

        if (maxAge is int max)
        {
            // Has NOT yet had their (max + 1)-th birthday.
            var bornAfter = today.AddYears(-(max + 1));
            q = q.Where(c => c.DateOfBirth > bornAfter);
        }

        return q;
    }

    /// <summary>Exact match (see README: case-sensitive, by design for index use).</summary>
    public static IQueryable<Candidate> WhereGender(this IQueryable<Candidate> q, string? gender)
    {
        if (string.IsNullOrWhiteSpace(gender)) return q;
        var g = gender.Trim();
        return q.Where(c => c.Gender == g);
    }

    /// <summary>Exact match (see README: case-sensitive, by design for index use).</summary>
    public static IQueryable<Candidate> WhereLocation(this IQueryable<Candidate> q, string? location)
    {
        if (string.IsNullOrWhiteSpace(location)) return q;
        var l = location.Trim();
        return q.Where(c => c.Location == l);
    }

    /// <summary>
    /// Age on <paramref name="today"/>, for the response projection ONLY — never
    /// used in a WHERE. EF Core evaluates it on the already-fetched
    /// date_of_birth of the rows in the page; it filters nothing.
    /// Uses the same birthday rule as <see cref="WhereAge"/> so the two agree.
    /// </summary>
    public static int? AgeOn(DateOnly? dateOfBirth, DateOnly today)
    {
        if (dateOfBirth is not DateOnly dob) return null;
        var age = today.Year - dob.Year;
        if (dob > today.AddYears(-age)) age--;     // birthday not reached yet this year
        return age;
    }
}
