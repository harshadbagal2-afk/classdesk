using System.Text.Json;
using ClassDesk.Api.Authorization;
using ClassDesk.Domain.Common;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Notices;
using ClassDesk.Domain.Enums;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClassDesk.Api.Controllers.v1;

[ApiController]
[Route("api/v1/notices")]
[Authorize]
[RequiresModule(InstituteModules.Notices)]
public sealed class NoticesController(INoticeService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<NoticeDto>>>> ListAll(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<NoticeDto>>.Ok(await service.ListAllAsync(ct), correlationId: currentUser.CorrelationId));

    [HttpGet("my")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<NoticeDto>>>> ListMy(CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<NoticeDto>>.Ok(await service.ListMyAsync(ct), correlationId: currentUser.CorrelationId));

    [HttpPost]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    [RequestSizeLimit(16 * 1024 * 1024)]
    public async Task<ActionResult<ApiResponse<NoticeDto>>> Create(
        [FromForm] string title,
        [FromForm] string body,
        [FromForm] bool isPinned,
        [FromForm] string targetsJson,
        IFormFile? file,
        [FromServices] IValidator<CreateNoticeRequest> validator,
        CancellationToken ct)
    {
        var targets = JsonSerializer.Deserialize<List<NoticeTargetInput>>(
            targetsJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true, Converters = { new global::System.Text.Json.Serialization.JsonStringEnumConverter() } })
            ?? [new NoticeTargetInput(NoticeTargetType.All)];

        var req = new CreateNoticeRequest(title, body, isPinned, targets);
        await validator.ValidateAndThrowAsync(req, ct);
        await using var stream = file?.OpenReadStream();
        var created = await service.CreateAsync(req, stream, file?.FileName, file?.ContentType, file?.Length ?? 0, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<NoticeDto>.Ok(created, "Notice posted and notifications queued.", currentUser.CorrelationId));
    }

    [HttpPost("{id:guid}/read")]
    public async Task<ActionResult<ApiResponse<object>>> MarkRead(Guid id, CancellationToken ct)
    {
        await service.MarkReadAsync(id, ct);
        return Ok(ApiResponse<object>.Ok(new { read = true }, correlationId: currentUser.CorrelationId));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<object>>> Delete(Guid id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return Ok(ApiResponse<object>.Ok(new { deleted = true }, "Notice deleted.", currentUser.CorrelationId));
    }
}

[ApiController]
[Route("api/v1/calendar")]
[Authorize]
public sealed class CalendarController(INoticeService service, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<CalendarEventDto>>>> List([FromQuery] Guid? academicYearId, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<CalendarEventDto>>.Ok(await service.GetCalendarAsync(academicYearId, ct), correlationId: currentUser.CorrelationId));

    [HttpPost]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<CalendarEventDto>>> Create(
        [FromBody] SaveCalendarEventRequest request, [FromServices] IValidator<SaveCalendarEventRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<CalendarEventDto>.Ok(await service.CreateCalendarEventAsync(request, ct), "Calendar event added.", currentUser.CorrelationId));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<ActionResult<ApiResponse<object>>> Delete(Guid id, CancellationToken ct)
    {
        await service.DeleteCalendarEventAsync(id, ct);
        return Ok(ApiResponse<object>.Ok(new { deleted = true }, "Calendar event deleted.", currentUser.CorrelationId));
    }
}
