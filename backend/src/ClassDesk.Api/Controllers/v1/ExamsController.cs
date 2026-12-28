using System.Text.Json;
using System.Text.Json.Serialization;
using ClassDesk.Api.Authorization;
using ClassDesk.Domain.Common;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Exams;
using ClassDesk.Domain.Enums;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/exams")]
[Authorize]
[RequiresModule(InstituteModules.Exams)]
public sealed class ExamsController(IOnlineExamService service, ICurrentUser currentUser) : ControllerBase
{
    private static readonly JsonSerializerOptions OptJson = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    // --- Question Bank ---
    [HttpGet("questions")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<QuestionDto>>>> GetQuestions([FromQuery] Guid? subjectId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<QuestionDto>>.Ok(await service.GetQuestionsAsync(subjectId, ct), correlationId: currentUser.CorrelationId));

    [HttpPost("questions")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<ApiResponse<QuestionDto>>> CreateQuestion(
        [FromForm] Guid subjectId,
        [FromForm] QuestionType type,
        [FromForm] string prompt,
        [FromForm] decimal defaultMarks,
        [FromForm] decimal defaultNegativeMarks,
        [FromForm] string? difficulty,
        [FromForm] string optionsJson,
        IFormFile? image,
        CancellationToken ct)
    {
        var opts = JsonSerializer.Deserialize<List<QuestionOptionInput>>(optionsJson, OptJson) ?? [];
        var req = new CreateQuestionRequest(subjectId, type, prompt, defaultMarks, defaultNegativeMarks, difficulty, opts);
        await using var stream = image?.OpenReadStream();
        var created = await service.CreateQuestionAsync(req, stream, image?.FileName, image?.ContentType, image?.Length ?? 0, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<QuestionDto>.Ok(created, "Question added to bank.", currentUser.CorrelationId));
    }

    [HttpDelete("questions/{id:guid}")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<object>>> DeleteQuestion(Guid id, CancellationToken ct)
    {
        await service.DeleteQuestionAsync(id, ct);
        return Ok(ApiResponse<object>.Ok(new { deleted = true }, "Question removed.", currentUser.CorrelationId));
    }

    // --- Exam Management ---
    [HttpGet]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ExamSummaryDto>>>> List([FromQuery] Guid? academicYearId, [FromQuery] Guid? sectionId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<ExamSummaryDto>>.Ok(await service.ListExamsAsync(academicYearId, sectionId, ct), correlationId: currentUser.CorrelationId));

    [HttpGet("my")]
    [Authorize(Policy = Policies.StudentOrAdmin)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ExamSummaryDto>>>> ListMy(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<ExamSummaryDto>>.Ok(await service.ListMyExamsAsync(ct), correlationId: currentUser.CorrelationId));

    [HttpPost]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<ExamSummaryDto>>> Create(
        [FromBody] CreateExamRequest request, [FromServices] IValidator<CreateExamRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        var created = await service.CreateExamAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<ExamSummaryDto>.Ok(created, $"Exam created ({created.Status}).", currentUser.CorrelationId));
    }

    [HttpPost("{id:guid}/submit-for-approval")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<ExamSummaryDto>>> SubmitForApproval(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<ExamSummaryDto>.Ok(await service.SubmitForApprovalAsync(id, ct), "Submitted for admin approval.", currentUser.CorrelationId));

    [HttpPost("{id:guid}/approve")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<ExamSummaryDto>>> Approve(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<ExamSummaryDto>.Ok(await service.ApproveExamAsync(id, ct), "Exam approved and published.", currentUser.CorrelationId));

    [HttpPost("{id:guid}/close")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<ExamSummaryDto>>> Close(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<ExamSummaryDto>.Ok(await service.CloseExamAsync(id, ct), "Exam closed.", currentUser.CorrelationId));

    [HttpPost("{id:guid}/grant-reattempt/{studentId:guid}")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<object>>> GrantReattempt(Guid id, Guid studentId, CancellationToken ct)
    {
        await service.GrantReattemptAsync(id, studentId, ct);
        return Ok(ApiResponse<object>.Ok(new { granted = true }, "Re-attempt granted.", currentUser.CorrelationId));
    }

    // --- Student Attempt (Server-Controlled Timer) ---
    [HttpPost("{id:guid}/start")]
    [Authorize(Policy = Policies.StudentOrAdmin)]
    public async Task<ActionResult<ApiResponse<StartExamResponse>>> Start(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<StartExamResponse>.Ok(await service.StartOrResumeAttemptAsync(id, ct), correlationId: currentUser.CorrelationId));

    [HttpPost("attempts/{attemptId:guid}/answer")]
    [Authorize(Policy = Policies.StudentOrAdmin)]
    public async Task<ActionResult<ApiResponse<object>>> SaveAnswer(Guid attemptId, [FromBody] SaveAnswerRequest request, CancellationToken ct)
    {
        await service.SaveAnswerAsync(attemptId, request, ct);
        return Ok(ApiResponse<object>.Ok(new { saved = true }, correlationId: currentUser.CorrelationId));
    }

    [HttpPost("attempts/{attemptId:guid}/sync")]
    [Authorize(Policy = Policies.StudentOrAdmin)]
    public async Task<ActionResult<ApiResponse<object>>> SyncAnswers(Guid attemptId, [FromBody] SyncAnswersRequest request, CancellationToken ct)
    {
        var count = await service.SyncAnswersAsync(attemptId, request, ct);
        return Ok(ApiResponse<object>.Ok(new { syncedCount = count }, "Offline answers synced.", currentUser.CorrelationId));
    }

    [HttpPost("attempts/{attemptId:guid}/violation")]
    [Authorize(Policy = Policies.StudentOrAdmin)]
    public async Task<ActionResult<ApiResponse<LogViolationResponse>>> LogViolation(Guid attemptId, [FromBody] LogViolationRequest request, CancellationToken ct) =>
        Ok(ApiResponse<LogViolationResponse>.Ok(await service.LogViolationAsync(attemptId, request, ct), correlationId: currentUser.CorrelationId));

    [HttpPost("attempts/{attemptId:guid}/submit")]
    [Authorize(Policy = Policies.StudentOrAdmin)]
    public async Task<ActionResult<ApiResponse<AttemptSubmitResultDto>>> Submit(Guid attemptId, CancellationToken ct) =>
        Ok(ApiResponse<AttemptSubmitResultDto>.Ok(await service.SubmitAttemptAsync(attemptId, false, ct), "Exam submitted.", currentUser.CorrelationId));

    // --- Attempts, Manual Grading & Analytics ---
    [HttpGet("{id:guid}/attempts")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ExamAttemptSummaryDto>>>> GetAttempts(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<ExamAttemptSummaryDto>>.Ok(await service.GetAttemptsAsync(id, ct), correlationId: currentUser.CorrelationId));

    [HttpGet("attempts/{attemptId:guid}/review")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<AttemptReviewDto>>> ReviewAttempt(Guid attemptId, CancellationToken ct) =>
        Ok(ApiResponse<AttemptReviewDto>.Ok(await service.GetAttemptReviewAsync(attemptId, ct), correlationId: currentUser.CorrelationId));

    [HttpPost("attempts/{attemptId:guid}/grade")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<AttemptSubmitResultDto>>> ManualGrade(
        Guid attemptId, [FromBody] ManualGradeRequest request, CancellationToken ct) =>
        Ok(ApiResponse<AttemptSubmitResultDto>.Ok(await service.ManualGradeAsync(attemptId, request, ct),
            "Manual grading saved and marks updated.", currentUser.CorrelationId));

    [HttpGet("{id:guid}/analytics")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<ExamAnalyticsDto>>> GetAnalytics(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<ExamAnalyticsDto>.Ok(await service.GetAnalyticsAsync(id, ct), correlationId: currentUser.CorrelationId));
}
