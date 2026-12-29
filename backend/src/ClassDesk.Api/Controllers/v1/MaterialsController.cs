using ClassDesk.Api.Authorization;
using ClassDesk.Domain.Common;
using ClassDesk.Application.Common.Helpers;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Materials;
using ClassDesk.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/materials")]
[Authorize]
[RequiresModule(InstituteModules.Materials)]
public sealed class MaterialsController(IStudyMaterialService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<StudyMaterialDto>>>> List(
        [FromQuery] Guid? academicYearId, [FromQuery] Guid? sectionId, [FromQuery] Guid? subjectId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<StudyMaterialDto>>.Ok(
            await service.ListAsync(academicYearId, sectionId, subjectId, ct), correlationId: currentUser.CorrelationId));

    /// <summary>
    /// Upload study material. Videos (mp4/m4v/webm/mov) up to 1 GB; documents up to 50 MB.
    /// A reverse proxy in front of the API must allow bodies this large (e.g. nginx client_max_body_size 1100m).
    /// </summary>
    [HttpPost]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    [RequestSizeLimit(AttachmentHelper.MaxMaterialRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = AttachmentHelper.MaxMaterialRequestBytes)]
    public async Task<ActionResult<ApiResponse<StudyMaterialDto>>> Create(
        [FromForm] Guid academicYearId,
        [FromForm] Guid sectionId,
        [FromForm] Guid subjectId,
        [FromForm] string title,
        [FromForm] string? description,
        [FromForm] StudyMaterialType type,
        [FromForm] string? externalUrl,
        [FromForm] bool? allowDownload,
        IFormFile? file,
        CancellationToken ct)
    {
        await using var stream = file?.OpenReadStream();
        var req = new CreateStudyMaterialRequest(academicYearId, sectionId, subjectId, title, description, type, externalUrl, allowDownload);
        var created = await service.CreateAsync(req, stream, file?.FileName, file?.ContentType, file?.Length ?? 0, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<StudyMaterialDto>.Ok(created, "Study material published.", currentUser.CorrelationId));
    }

    /// <summary>
    /// Signed, short-lived links to watch/view (and, if allowed, download) the material's file.
    /// Needed because video players and PDF viewers can't send the sign-in token.
    /// </summary>
    [HttpGet("{id:guid}/access")]
    public async Task<ActionResult<ApiResponse<MaterialAccessDto>>> Access(Guid id, CancellationToken ct)
    {
        var access = await service.GetAccessAsync(id, ct);
        Response.Headers.CacheControl = "no-store";
        return Ok(ApiResponse<MaterialAccessDto>.Ok(access, correlationId: currentUser.CorrelationId));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<object>>> Delete(Guid id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return Ok(ApiResponse<object>.Ok(new { deleted = true }, "Study material removed.", currentUser.CorrelationId));
    }
}

/// <summary>
/// Serves study-material files through signed links from <c>GET /materials/{id}/access</c>.
/// No sign-in: the link's signature and expiry are the permission. Supports HTTP Range requests
/// so videos can seek and downloads can resume.
/// </summary>
[ApiController]
[Route("api/v1/media")]
[AllowAnonymous]
public sealed class MediaController(IStudyMaterialService service, IConfiguration configuration) : ControllerBase
{
    [HttpGet("{attachmentId:guid}")]
    public async Task<IActionResult> Get(
        Guid attachmentId, [FromQuery] long exp, [FromQuery] string? mode, [FromQuery] string? sig, CancellationToken ct)
    {
        var media = await service.OpenSignedMediaAsync(attachmentId, mode, exp, sig, ct);

        // The web app shows PDFs in a frame: allow framing by the app's own origins (default is DENY).
        Response.Headers.Remove(HeaderNames.XFrameOptions);
        var cfgOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        var envOrigins = (configuration["CORS_ALLOWED_ORIGINS"] ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var frameOrigins = cfgOrigins.Concat(envOrigins).Select(o => o.TrimEnd('/')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (configuration.GetValue("Cors:AllowVercelOrigins", false)) frameOrigins.Add("https://*.vercel.app");
        Response.Headers.ContentSecurityPolicy = "frame-ancestors 'self'" + (frameOrigins.Count > 0 ? " " + string.Join(' ', frameOrigins) : string.Empty);
        Response.Headers.CacheControl = "private, max-age=3600";

        if (media.Inline)
        {
            var disposition = new ContentDispositionHeaderValue("inline");
            disposition.SetHttpFileName(media.FileName);
            Response.Headers.ContentDisposition = disposition.ToString();
            return File(media.Content, media.ContentType, enableRangeProcessing: true);
        }

        return File(media.Content, media.ContentType, media.FileName, enableRangeProcessing: true);
    }
}
