using System.Diagnostics;
using CandidateSearch.Api.Common;
using CandidateSearch.Api.Data;
using CandidateSearch.Api.Domain;
using CandidateSearch.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CandidateSearch.Api.Features.Candidates;

/// <summary>
/// Every candidate-facing endpoint lives under this controller, and [Authorize]
/// sits on the class — so a new action is protected by default rather than by
/// someone remembering to add an attribute. Task 3's search is added here.
/// </summary>
[ApiController]
[Route("api/candidates")]
[Authorize]
public class CandidatesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ICurrentUser _me;
    private readonly ServerTimingRecorder _timing;

    public CandidatesController(AppDbContext db, ICurrentUser me, ServerTimingRecorder timing)
    {
        _db = db;
        _me = me;
        _timing = timing;
    }

    /// <summary>
    /// Proves the Task 2 chain end to end: the token was validated, the claims
    /// were read, and the id in them resolves to a real row.
    /// </summary>
    [HttpGet("me")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Me(CancellationToken ct)
    {
        // Read the claims BEFORE building the query. If they are read inside the
        // lambda, EF evaluates them during translation and wraps any
        // InvalidTokenException in its own InvalidOperationException, which the
        // middleware then reports as a 500 instead of a 401.
        var candidateId = _me.CandidateId;

        // No tenant predicate: the global query filter adds it.
        var me = await _db.Candidates
            .Where(c => c.Id == candidateId)
            .Select(c => new
            {
                c.Id, c.Email, c.Name, c.DateOfBirth,
                c.Gender, c.Location, c.Education,
                c.CreatedAt, c.LastLoginAt
            })
            .FirstOrDefaultAsync(ct);

        // A valid signature over a deleted candidate is still an invalid caller.
        if (me is null) return Unauthorized();

        return Ok(me);
    }

    /// <summary>
    /// One candidate by id, in the same shape as a search result.
    ///
    /// Another tenant's id returns 404, exactly like an id that never existed,
    /// never 403: a 403 would confirm the row exists, just not for you, which
    /// is itself a cross-tenant leak (ids can be probed). The query below has
    /// no tenant predicate; the global query filter adds it, so another
    /// tenant's row is simply not found.
    /// </summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(CandidateSearchItem), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var item = await _db.Candidates
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new CandidateSearchItem(
                c.Id,
                c.Name,
                CandidateSearchFilters.AgeOn(c.DateOfBirth, today),
                c.Education,
                c.Location,
                c.CreatedAt,
                c.LastLoginAt))
            .FirstOrDefaultAsync(ct);

        if (item is null)
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Not found",
                Detail = "No candidate with this id."
            }.WithTraceId(HttpContext));

        return Ok(item);
    }

    /// <summary>
    /// The education and gender values search accepts, from the backend's own
    /// vocabulary — the single source of truth for the frontend's filter
    /// controls. Protected like every action here (class-level [Authorize]).
    /// </summary>
    [HttpGet("filter-options")]
    [ProducesResponseType(typeof(FilterOptionsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult FilterOptions() =>
        Ok(new FilterOptionsResponse(CandidateVocabulary.Educations, CandidateVocabulary.Genders));

    /// <summary>
    /// Candidate search. Everything runs in PostgreSQL: one IQueryable is built,
    /// every filter composes onto it, and it is materialised once at the end.
    /// No ToList/AsEnumerable before the final projection. Exactly two SQL
    /// statements per request: the COUNT and the page query.
    /// </summary>
    [HttpGet("search")]
    [ProducesResponseType(typeof(CandidateSearchResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Search([FromQuery] CandidateSearchQuery q, CancellationToken ct)
    {
        // Claims read into locals before the query (see Me()).
        var callerId = _me.CandidateId;

        // One "today" per request, in UTC, so the age filter boundaries and the
        // age shown in the response are computed from the same date.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var query = Filtered(q, callerId, today);

        // Validated already by CandidateSearchQuery.Validate, so never null here.
        var sortField  = CandidateSort.ParseField(q.SortBy)!.Value;
        var descending = CandidateSort.ParseDescending(q.SortOrder)!.Value;
        var skip       = (q.Page - 1) * q.PageSize;

        // Statement 1: COUNT(*) over the same filtered query, before paging.
        var t0 = Stopwatch.GetTimestamp();
        var totalCount = await query.CountAsync(ct);
        _timing.Record("db-count", t0);

        // Statement 2: ORDER BY + LIMIT/OFFSET + projection, materialised once.
        // Projection to the DTO: SQL selects only these columns — never
        // password_hash. Age is computed from the fetched date_of_birth.
        t0 = Stopwatch.GetTimestamp();
        var items = await query
            .OrderForSearch(sortField, descending)
            .Skip(skip)
            .Take(q.PageSize)
            .Select(c => new CandidateSearchItem(
                c.Id,
                c.Name,
                CandidateSearchFilters.AgeOn(c.DateOfBirth, today),
                c.Education,
                c.Location,
                c.CreatedAt,
                c.LastLoginAt))
            .ToListAsync(ct);
        _timing.Record("db-page", t0);

        return Ok(new CandidateSearchResponse(q.Page, q.PageSize, totalCount, items));
    }

    /// <summary>
    /// Keyset (cursor) pagination — an ALTERNATIVE to the OFFSET search above,
    /// added after the Task 13 benchmark showed COUNT(*) dominating unfiltered
    /// searches and OFFSET degrading on deep pages (benchmark/RESULTS.md).
    /// Same filters; order fixed to created_at DESC, id DESC; ONE SQL statement:
    /// no COUNT, no OFFSET — "rows after (created_at, id) of the cursor", LIMIT
    /// pageSize + 1 to learn whether a next page exists.
    /// </summary>
    [HttpGet("search/keyset")]
    [ProducesResponseType(typeof(KeysetSearchResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> SearchKeyset([FromQuery] KeysetSearchQuery q, CancellationToken ct)
    {
        var callerId = _me.CandidateId;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var query = Filtered(q, callerId, today);
        if (q.Cursor is { } cursor)
        {
            var afterCreatedAt = cursor.CreatedAt;
            var afterId = cursor.Id;
            // Row-value comparison: (created_at, id) < (@afterCreatedAt, @afterId).
            query = query.Where(c => EF.Functions.LessThan(
                ValueTuple.Create(c.CreatedAt, c.Id), ValueTuple.Create(afterCreatedAt, afterId)));
        }

        var t0 = Stopwatch.GetTimestamp();
        var rows = await query
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .Take(q.PageSize + 1)
            .Select(c => new CandidateSearchItem(
                c.Id,
                c.Name,
                CandidateSearchFilters.AgeOn(c.DateOfBirth, today),
                c.Education,
                c.Location,
                c.CreatedAt,
                c.LastLoginAt))
            .ToListAsync(ct);
        _timing.Record("db-page", t0);

        var hasMore = rows.Count > q.PageSize;
        if (hasMore) rows.RemoveAt(rows.Count - 1);
        var next = hasMore ? new KeysetCursor(rows[^1].CreatedAt, rows[^1].Id).Encode() : null;
        return Ok(new KeysetSearchResponse(q.PageSize, rows, next));
    }

    /// <summary>
    /// The filtered candidate query shared by both search endpoints (tenant
    /// scope comes from the global query filter), the caller excluded in SQL
    /// (Task 3), then every supplied filter.
    /// Nothing executes here.
    /// </summary>
    private IQueryable<Candidate> Filtered(CandidateFilterQuery q, int callerId, DateOnly today) =>
        _db.Candidates
            .AsNoTracking()
            // Task 3: the caller is excluded in the WHERE clause, never after the query.
            .Where(c => c.Id != callerId)
            .WhereAge(q.MinAge, q.MaxAge, today)
            .WhereGender(q.Gender)
            .WhereLocation(q.Location)
            .WhereEducationIn(q.EducationValues())
            .WhereCreatedBetween(q.CreatedFrom, q.CreatedTo)
            .WhereLastLoginBetween(q.LastLoginFrom, q.LastLoginTo);
}
