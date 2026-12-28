using ClassDesk.Api.Authorization;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Students;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/students")]
[Authorize(Policy = Policies.StaffOnly)]
public sealed class StudentsController(IStudentService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<PagedResult<StudentListItemDto>>>> List(
        [FromQuery] string? search,
        [FromQuery] Guid? academicYearId,
        [FromQuery] Guid? classRoomId,
        [FromQuery] Guid? sectionId,
        [FromQuery] bool? isActive,
        [FromQuery] string? sortBy = "name",
        [FromQuery] string? sortDir = "asc",
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await service.ListAsync(
            new StudentQueryParams(search, academicYearId, classRoomId, sectionId, isActive, sortBy, sortDir, page, pageSize), ct);
        return Ok(ApiResponse<PagedResult<StudentListItemDto>>.Ok(result, correlationId: currentUser.CorrelationId));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApiResponse<StudentDetailDto>>> GetById(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<StudentDetailDto>.Ok(await service.GetByIdAsync(id, ct), correlationId: currentUser.CorrelationId));

    [HttpPost]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<StudentDetailDto>>> Create(
        [FromBody] SaveStudentRequest request, [FromServices] IValidator<SaveStudentRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        var created = await service.CreateAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<StudentDetailDto>.Ok(created, "Student admitted. Default login must change password on first sign-in.", currentUser.CorrelationId));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<StudentDetailDto>>> Update(
        Guid id, [FromBody] SaveStudentRequest request, [FromServices] IValidator<SaveStudentRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return Ok(ApiResponse<StudentDetailDto>.Ok(await service.UpdateAsync(id, request, ct), "Student updated.", currentUser.CorrelationId));
    }

    [HttpPatch("{id:guid}/status")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<StudentDetailDto>>> SetStatus(
        Guid id, [FromBody] UpdateStudentStatusRequest request, CancellationToken ct) =>
        Ok(ApiResponse<StudentDetailDto>.Ok(await service.SetStatusAsync(id, request.IsActive, ct),
            request.IsActive ? "Student activated." : "Student deactivated.", currentUser.CorrelationId));

    [HttpPost("{id:guid}/photo")]
    [Authorize(Policy = Policies.AdminOnly)]
    [RequestSizeLimit(3 * 1024 * 1024)]
    public async Task<ActionResult<ApiResponse<object>>> UploadPhoto(Guid id, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        await service.UploadPhotoAsync(id, stream, file.FileName, file.ContentType, file.Length, ct);
        return Ok(ApiResponse<object>.Ok(new { uploaded = true }, "Photo uploaded.", currentUser.CorrelationId));
    }

    [HttpGet("{id:guid}/photo")]
    public async Task<IActionResult> GetPhoto(Guid id, CancellationToken ct)
    {
        var (stream, contentType, fileName) = await service.GetPhotoAsync(id, ct);
        return File(stream, contentType, fileName);
    }

    [HttpGet("import/template")]
    [Authorize(Policy = Policies.AdminOnly)]
    public IActionResult DownloadImportTemplate()
    {
        var bytes = service.GetImportTemplate();
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "classdesk-students-template.xlsx");
    }

    [HttpPost("import")]
    [Authorize(Policy = Policies.AdminOnly)]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<ApiResponse<StudentImportResult>>> Import(
        IFormFile file, [FromForm] Guid academicYearId, [FromForm] bool dryRun = false, CancellationToken ct = default)
    {
        await using var stream = file.OpenReadStream();
        var result = await service.ImportAsync(stream, file.FileName, academicYearId, dryRun, ct);
        var msg = dryRun
            ? $"Validation complete: {result.ImportedCount} valid, {result.FailedCount} error row(s)."
            : $"Imported {result.ImportedCount} of {result.TotalRows} student(s).";
        return Ok(ApiResponse<StudentImportResult>.Ok(result, msg, currentUser.CorrelationId));
    }

    [HttpGet("export")]
    [Authorize(Policy = Policies.AdminOrAccountant)]
    public async Task<IActionResult> Export(
        [FromQuery] string? search,
        [FromQuery] Guid? academicYearId,
        [FromQuery] Guid? classRoomId,
        [FromQuery] Guid? sectionId,
        [FromQuery] bool? isActive,
        CancellationToken ct = default)
    {
        var bytes = await service.ExportAsync(new StudentQueryParams(search, academicYearId, classRoomId, sectionId, isActive), ct);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "classdesk-students.xlsx");
    }
}
