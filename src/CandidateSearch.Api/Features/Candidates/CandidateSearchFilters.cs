using CandidateSearch.Api.Domain;
using Microsoft.EntityFrameworkCore;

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
    /// Education multi-select as ONE SQL predicate: <c>list.Contains(column)</c>
    /// is translated by EF Core into a single <c>IN (...)</c> — not one query per
    /// value, not a chain of ORs, not an in-memory filter. An empty list means no
    /// filter. A NULL education never matches.
    /// <para>
    /// Why <c>EF.MultipleParameters</c>: Npgsql's default translation of
    /// Contains is <c>education = ANY(@array) OR (education IS NULL AND
    /// array_position(@array, NULL) IS NOT NULL)</c> — the second arm exists
    /// because the column is nullable and EF cannot prove the array has no
    /// nulls, and that OR gets in the way of using ix_candidates_tenant_education.
    /// Expanding to one parameter per value gives a plain
    /// <c>education IN (@p1, @p2, ...)</c> (a single value becomes
    /// <c>education = @p1</c>). Trade-off: each distinct list length is its own
    /// SQL text and cached plan — fine for a multi-select of a handful of values.
    /// </para>
    /// </summary>
    public static IQueryable<Candidate> WhereEducationIn(this IQueryable<Candidate> q, List<string> educations)
    {
        if (educations.Count == 0) return q;
        return q.Where(c => EF.MultipleParameters(educations).Contains(c.Education!));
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
