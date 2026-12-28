using ClassDesk.Api.Authorization;
using ClassDesk.Domain.Common;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Marks;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/marks")]
[Authorize]
[RequiresModule(InstituteModules.Marks)]
public sealed class MarksController(IMarksService service, ICurrentUser currentUser) : ControllerBase
{
    // Online exams are filed under these exam types too, so the list stays open while either feature is on.
    [HttpGet("exam-types")]
    [RequiresModule(InstituteModules.Marks, InstituteModules.Exams)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ExamTypeDto>>>> GetExamTypes([FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<ExamTypeDto>>.Ok(await service.GetExamTypesAsync(academicYearId, ct), correlationId: currentUser.CorrelationId));

    [HttpPost("exam-types")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<ExamTypeDto>>> CreateExamType(
        [FromBody] SaveExamTypeRequest request, [FromServices] IValidator<SaveExamTypeRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<ExamTypeDto>.Ok(await service.CreateExamTypeAsync(request, ct), "Exam type created.", currentUser.CorrelationId));
    }

    [HttpDelete("exam-types/{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<object>>> DeleteExamType(Guid id, CancellationToken ct)
    {
        await service.DeleteExamTypeAsync(id, ct);
        return Ok(ApiResponse<object>.Ok(new { deleted = true }, "Exam type removed.", currentUser.CorrelationId));
    }

    [HttpGet("grade-scale")]
    public async Task<ActionResult<ApiResponse<GradeScaleDto>>> GetGradeScale(CancellationToken ct) =>
        Ok(ApiResponse<GradeScaleDto>.Ok(await service.GetGradeScaleAsync(ct), correlationId: currentUser.CorrelationId));

    [HttpPut("grade-scale")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<GradeScaleDto>>> UpdateGradeScale([FromBody] UpdateGradeScaleRequest request, CancellationToken ct) =>
        Ok(ApiResponse<GradeScaleDto>.Ok(await service.UpdateGradeScaleAsync(request, ct), "Grade scale updated.", currentUser.CorrelationId));

    [HttpGet("sheet")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MarkSheetRowDto>>>> GetSheet(
        [FromQuery] Guid academicYearId, [FromQuery] Guid examTypeId, [FromQuery] Guid sectionId, [FromQuery] Guid subjectId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<MarkSheetRowDto>>.Ok(
            await service.GetMarkSheetAsync(academicYearId, examTypeId, sectionId, subjectId, ct),
            correlationId: currentUser.CorrelationId));

    [HttpPost("sheet")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MarkSheetRowDto>>>> SaveSheet(
        [FromBody] SaveMarkSheetRequest request, [FromServices] IValidator<SaveMarkSheetRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return Ok(ApiResponse<IReadOnlyList<MarkSheetRowDto>>.Ok(
            await service.SaveMarkSheetAsync(request, ct), "Marks saved and grades calculated.", currentUser.CorrelationId));
    }

    [HttpGet("section-results")]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<SectionResultRowDto>>>> GetSectionResults(
        [FromQuery] Guid academicYearId, [FromQuery] Guid examTypeId, [FromQuery] Guid sectionId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<SectionResultRowDto>>.Ok(
            await service.GetSectionResultsAsync(academicYearId, examTypeId, sectionId, ct),
            correlationId: currentUser.CorrelationId));

    [HttpGet("my-results")]
    [Authorize(Policy = Policies.StudentOrAdmin)]
    public async Task<ActionResult<ApiResponse<StudentProgressDto>>> GetMyResults([FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<StudentProgressDto>.Ok(await service.GetMyResultsAsync(academicYearId, ct), correlationId: currentUser.CorrelationId));

    [HttpGet("my-report-card")]
    [Authorize(Policy = Policies.StudentOrAdmin)]
    public async Task<IActionResult> DownloadMyReportCard(
        [FromQuery] Guid? academicYearId, [FromQuery] Guid examTypeId, CancellationToken ct)
    {
        var pdf = await service.GenerateMyReportCardPdfAsync(academicYearId, examTypeId, ct);
        return File(pdf, "application/pdf", $"my-report-card-{examTypeId:N}.pdf");
    }

    [HttpGet("student/{studentId:guid}")]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<ActionResult<ApiResponse<StudentProgressDto>>> GetStudentProgress(
        Guid studentId, [FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<StudentProgressDto>.Ok(await service.GetStudentProgressAsync(studentId, academicYearId, ct), correlationId: currentUser.CorrelationId));

    [HttpGet("report-card/student/{studentId:guid}")]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<IActionResult> DownloadStudentReportCard(
        Guid studentId, [FromQuery] Guid academicYearId, [FromQuery] Guid examTypeId, CancellationToken ct)
    {
        var pdf = await service.GenerateStudentReportCardPdfAsync(studentId, academicYearId, examTypeId, ct);
        return File(pdf, "application/pdf", $"report-card-{studentId:N}.pdf");
    }

    [HttpGet("report-card/section/{sectionId:guid}")]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<IActionResult> DownloadSectionReportCards(
        Guid sectionId, [FromQuery] Guid academicYearId, [FromQuery] Guid examTypeId, CancellationToken ct)
    {
        var pdf = await service.GenerateSectionReportCardsPdfAsync(sectionId, academicYearId, examTypeId, ct);
        return File(pdf, "application/pdf", $"report-cards-section-{sectionId:N}.pdf");
    }
}
