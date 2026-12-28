using ClassDesk.Api.Authorization;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Academics;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/academics")]
[Authorize(Policy = Policies.StaffOnly)]
public sealed class AcademicsController(IAcademicService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("years")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AcademicYearDto>>>> GetYears(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<AcademicYearDto>>.Ok(await service.GetYearsAsync(ct), correlationId: currentUser.CorrelationId));

    [HttpPost("years")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<AcademicYearDto>>> CreateYear(
        [FromBody] SaveAcademicYearRequest request, [FromServices] IValidator<SaveAcademicYearRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        var created = await service.CreateYearAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<AcademicYearDto>.Ok(created, "Academic year created.", currentUser.CorrelationId));
    }

    [HttpPut("years/{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<AcademicYearDto>>> UpdateYear(
        Guid id, [FromBody] SaveAcademicYearRequest request, [FromServices] IValidator<SaveAcademicYearRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return Ok(ApiResponse<AcademicYearDto>.Ok(await service.UpdateYearAsync(id, request, ct), "Academic year updated.", currentUser.CorrelationId));
    }

    [HttpPost("years/{id:guid}/activate")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<AcademicYearDto>>> ActivateYear(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<AcademicYearDto>.Ok(await service.ActivateYearAsync(id, ct), "Active academic year switched.", currentUser.CorrelationId));

    [HttpGet("classes")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ClassRoomDto>>>> GetClasses([FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<ClassRoomDto>>.Ok(await service.GetClassesAsync(academicYearId, ct), correlationId: currentUser.CorrelationId));

    [HttpPost("classes")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<ClassRoomDto>>> CreateClass(
        [FromBody] SaveClassRoomRequest request, [FromServices] IValidator<SaveClassRoomRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<ClassRoomDto>.Ok(await service.CreateClassAsync(request, ct), "Class created.", currentUser.CorrelationId));
    }

    [HttpPut("classes/{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<ClassRoomDto>>> UpdateClass(
        Guid id, [FromBody] SaveClassRoomRequest request, [FromServices] IValidator<SaveClassRoomRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return Ok(ApiResponse<ClassRoomDto>.Ok(await service.UpdateClassAsync(id, request, ct), "Class updated.", currentUser.CorrelationId));
    }

    [HttpDelete("classes/{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<object>>> DeleteClass(Guid id, CancellationToken ct)
    {
        await service.DeleteClassAsync(id, ct);
        return Ok(ApiResponse<object>.Ok(new { deleted = true }, "Class deleted.", currentUser.CorrelationId));
    }

    [HttpPost("sections")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<SectionSummaryDto>>> CreateSection(
        [FromBody] SaveSectionRequest request, [FromServices] IValidator<SaveSectionRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<SectionSummaryDto>.Ok(await service.CreateSectionAsync(request, ct), "Section created.", currentUser.CorrelationId));
    }

    [HttpPut("sections/{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<SectionSummaryDto>>> UpdateSection(
        Guid id, [FromBody] SaveSectionRequest request, [FromServices] IValidator<SaveSectionRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return Ok(ApiResponse<SectionSummaryDto>.Ok(await service.UpdateSectionAsync(id, request, ct), "Section updated.", currentUser.CorrelationId));
    }

    [HttpDelete("sections/{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<object>>> DeleteSection(Guid id, CancellationToken ct)
    {
        await service.DeleteSectionAsync(id, ct);
        return Ok(ApiResponse<object>.Ok(new { deleted = true }, "Section deleted.", currentUser.CorrelationId));
    }

    [HttpGet("subjects")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<SubjectDto>>>> GetSubjects(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<SubjectDto>>.Ok(await service.GetSubjectsAsync(ct), correlationId: currentUser.CorrelationId));

    [HttpPost("subjects")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<SubjectDto>>> CreateSubject(
        [FromBody] SaveSubjectRequest request, [FromServices] IValidator<SaveSubjectRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<SubjectDto>.Ok(await service.CreateSubjectAsync(request, ct), "Subject created.", currentUser.CorrelationId));
    }

    [HttpPut("subjects/{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<SubjectDto>>> UpdateSubject(
        Guid id, [FromBody] SaveSubjectRequest request, [FromServices] IValidator<SaveSubjectRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return Ok(ApiResponse<SubjectDto>.Ok(await service.UpdateSubjectAsync(id, request, ct), "Subject updated.", currentUser.CorrelationId));
    }

    [HttpDelete("subjects/{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<object>>> DeleteSubject(Guid id, CancellationToken ct)
    {
        await service.DeleteSubjectAsync(id, ct);
        return Ok(ApiResponse<object>.Ok(new { deleted = true }, "Subject deleted.", currentUser.CorrelationId));
    }

    [HttpGet("class-subjects")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ClassSubjectDto>>>> GetClassSubjects(
        [FromQuery] Guid academicYearId, [FromQuery] Guid? classRoomId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<ClassSubjectDto>>.Ok(await service.GetClassSubjectsAsync(academicYearId, classRoomId, ct), correlationId: currentUser.CorrelationId));

    [HttpPost("class-subjects")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<ClassSubjectDto>>> AddClassSubject(
        [FromBody] SaveClassSubjectRequest request, [FromServices] IValidator<SaveClassSubjectRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<ClassSubjectDto>.Ok(await service.AddClassSubjectAsync(request, ct), "Subject mapped to class.", currentUser.CorrelationId));
    }

    [HttpDelete("class-subjects/{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<object>>> DeleteClassSubject(Guid id, CancellationToken ct)
    {
        await service.DeleteClassSubjectAsync(id, ct);
        return Ok(ApiResponse<object>.Ok(new { deleted = true }, "Curriculum mapping removed.", currentUser.CorrelationId));
    }

    [HttpGet("teacher-assignments")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<TeacherAssignmentDto>>>> GetTeacherAssignments(
        [FromQuery] Guid academicYearId, [FromQuery] Guid? sectionId, [FromQuery] Guid? teacherId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<TeacherAssignmentDto>>.Ok(await service.GetTeacherAssignmentsAsync(academicYearId, sectionId, teacherId, ct), correlationId: currentUser.CorrelationId));

    [HttpPost("teacher-assignments")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<TeacherAssignmentDto>>> AddTeacherAssignment(
        [FromBody] SaveTeacherAssignmentRequest request, [FromServices] IValidator<SaveTeacherAssignmentRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created, ApiResponse<TeacherAssignmentDto>.Ok(await service.AddTeacherAssignmentAsync(request, ct), "Teacher assigned.", currentUser.CorrelationId));
    }

    [HttpDelete("teacher-assignments/{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<object>>> DeleteTeacherAssignment(Guid id, CancellationToken ct)
    {
        await service.DeleteTeacherAssignmentAsync(id, ct);
        return Ok(ApiResponse<object>.Ok(new { deleted = true }, "Teacher assignment removed.", currentUser.CorrelationId));
    }

    [HttpPost("promote-students")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<PromoteStudentsResult>>> PromoteStudents(
        [FromBody] PromoteStudentsRequest request, [FromServices] IValidator<PromoteStudentsRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        var result = await service.PromoteStudentsAsync(request, ct);
        return Ok(ApiResponse<PromoteStudentsResult>.Ok(result, $"Processed {result.ProcessedCount} student(s).", currentUser.CorrelationId));
    }
}
