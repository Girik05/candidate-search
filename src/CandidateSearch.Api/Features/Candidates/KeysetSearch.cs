using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;

namespace CandidateSearch.Api.Features.Candidates;

/// <summary>
/// Query-string parameters for GET /api/candidates/search/keyset: the same
/// filters as the OFFSET search, plus keyset (cursor) pagination. Added by the
/// Task 13 benchmark as an ALTERNATIVE to OFFSET for deep paging — the OFFSET
/// endpoint is unchanged, because the brief's response shape needs
/// page / pageSize / totalCount, which keyset pagination cannot give cheaply.
///
/// Order is fixed: created_at DESC, id DESC (the default sort). The cursor is
/// opaque; pass back the previous response's nextCursor as `after`.
/// </summary>
public class KeysetSearchQuery : CandidateFilterQuery
{
    /// <summary>1..100, as on the OFFSET endpoint.</summary>
    [Range(1, 100)] public int PageSize { get; set; } = 20;

    /// <summary>The previous page's nextCursor; omit for the first page.</summary>
    [MaxLength(200)] public string? After { get; set; }

    /// <summary>The decoded cursor, if <see cref="After"/> was supplied and valid.</summary>
    public KeysetCursor? Cursor => After is null ? null : KeysetCursor.TryDecode(After);

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (After is not null && KeysetCursor.TryDecode(After) is null)
            yield return new ValidationResult("after is not a valid cursor.", [nameof(After)]);
        foreach (var r in base.Validate(validationContext)) yield return r;
    }
}

/// <summary>
/// Position after the last row of a page: its (created_at, id). Encoded as
/// base64url("v1:{ticks}:{id}") — opaque to clients, versioned for change.
/// </summary>
public sealed record KeysetCursor(DateTime CreatedAt, int Id)
{
    public string Encode() =>
        Convert.ToBase64String(Encoding.ASCII.GetBytes(
                $"v1:{CreatedAt.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture)}:{Id.ToString(CultureInfo.InvariantCulture)}"))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static KeysetCursor? TryDecode(string value)
    {
        try
        {
            var b64 = value.Replace('-', '+').Replace('_', '/');
            b64 += new string('=', (4 - b64.Length % 4) % 4);
            var parts = Encoding.ASCII.GetString(Convert.FromBase64String(b64)).Split(':');
            if (parts.Length != 3 || parts[0] != "v1") return null;
            if (!long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)) return null;
            if (!int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return null;
            if (ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks) return null;
            return new KeysetCursor(new DateTime(ticks, DateTimeKind.Utc), id);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

/// <summary>
/// Keyset page. No page number and no totalCount — that is the point: no
/// COUNT(*) and no OFFSET, so every page costs the same however deep it is.
/// </summary>
public record KeysetSearchResponse(
    int PageSize,
    IReadOnlyList<CandidateSearchItem> Items,
    string? NextCursor);
