using ClassDesk.Api.Authorization;
using ClassDesk.Domain.Common;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Homework;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/homework")]
[Authorize]
[RequiresModule(InstituteModules.Homework)]
public sealed class HomeworkController(IHomeworkService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AssignmentDto>>>> List(
        [FromQuery] Guid? academicYearId, [FromQuery] Guid? sectionId, [FromQuery] Guid? subjectId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<AssignmentDto>>.Ok(
            await service.ListAsync(academicYearId, sectionId, subjectId, ct),
            correlationId: currentUser.CorrelationId));

    [HttpPost]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    [RequestSizeLimit(16 * 1024 * 1024)]
    public async Task<ActionResult<ApiResponse<AssignmentDto>>> Create(
        [FromForm] Guid academicYearId,
        [FromForm] Guid sectionId,
        [FromForm] Guid subjectId,
        [FromForm] string title,
        [FromForm] string description,
        [FromForm] DateTime dueAtUtc,
        [FromForm] decimal? maxMarks,
        IFormFile? file,
        [FromServices] IValidator<CreateAssignmentRequest> validator,
        CancellationToken ct)
    {
        var req = new CreateAssignmentRequest(academicYearId, sectionId, subjectId, title, description, dueAtUtc, maxMarks);
        await validator.ValidateAndThrowAsync(req, ct);
        await using var stream = file?.OpenReadStream();
        var created = await service.CreateAsync(req, stream, file?.FileName, file?.ContentType, file?.Length ?? 0, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<AssignmentDto>.Ok(created, "Homework posted and students notified.", currentUser.CorrelationId));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<object>>> Delete(Guid id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return Ok(ApiResponse<object>.Ok(new { deleted = true }, "Homework deleted.", currentUser.CorrelationId));
    }

    [HttpGet("{id:guid}/submissions")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<SubmissionRosterItemDto>>>> GetSubmissions(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<SubmissionRosterItemDto>>.Ok(
            await service.GetSubmissionsAsync(id, ct), correlationId: currentUser.CorrelationId));

    [HttpPost("{id:guid}/submit")]
    [Authorize(Policy = Policies.StudentOrAdmin)]
    [RequestSizeLimit(16 * 1024 * 1024)]
    public async Task<ActionResult<ApiResponse<SubmissionRosterItemDto>>> Submit(
        Guid id, [FromForm] string? answerText, IFormFile? file, CancellationToken ct)
    {
        await using var stream = file?.OpenReadStream();
        return Ok(ApiResponse<SubmissionRosterItemDto>.Ok(
            await service.SubmitAsync(id, answerText, stream, file?.FileName, file?.ContentType, file?.Length ?? 0, ct),
            "Homework submitted.", currentUser.CorrelationId));
    }

    [HttpPost("submissions/{submissionId:guid}/grade")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<SubmissionRosterItemDto>>> Grade(
        Guid submissionId, [FromBody] GradeSubmissionRequest request, CancellationToken ct) =>
        Ok(ApiResponse<SubmissionRosterItemDto>.Ok(
            await service.GradeAsync(submissionId, request, ct),
            "Submission graded.", currentUser.CorrelationId));

    [HttpGet("attachments/{attachmentId:guid}")]
    public async Task<IActionResult> DownloadAttachment(Guid attachmentId, CancellationToken ct)
    {
        var (stream, contentType, fileName) = await service.DownloadAttachmentAsync(attachmentId, ct);
        return File(stream, contentType, fileName);
    }
}
