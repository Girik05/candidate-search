using CandidateSearch.Api.Data;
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

    public CandidatesController(AppDbContext db, ICurrentUser me)
    {
        _db = db;
        _me = me;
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
        var tenantId    = _me.TenantId;
        var candidateId = _me.CandidateId;

        var me = await _db.Candidates
            .Where(c => c.TenantId == tenantId && c.Id == candidateId)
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
}
