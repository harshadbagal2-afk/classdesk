using ClassDesk.Api.Authorization;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Application.Common.Models;
using ClassDesk.Application.Features.Live;
using ClassDesk.Domain.Common;
using ClassDesk.Domain.Enums;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ClassDesk.Api.Controllers.v1;

/// <summary>What parent meetings and online classes share: details, joining, ending, cancelling, the host's tools.</summary>
public abstract class LiveSessionControllerBase(ILiveSessionService service, ICurrentUser currentUser) : ControllerBase
{
    protected abstract LiveSessionKind Kind { get; }
    protected ILiveSessionService Service => service;
    protected ICurrentUser CurrentUser => currentUser;

    /// <param name="scope"><c>upcoming</c> (default: booked or running) or <c>past</c>.</param>
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<LiveSessionDto>>>> List([FromQuery] string? scope, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<LiveSessionDto>>.Ok(await service.ListAsync(Kind, scope, ct), correlationId: currentUser.CorrelationId));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ApiResponse<LiveSessionDto>>> Get(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<LiveSessionDto>.Ok(await service.GetAsync(Kind, id, ct), correlationId: currentUser.CorrelationId));

    /// <summary>A join pass for the call. The host's first join starts it.</summary>
    [HttpPost("{id:guid}/join")]
    public async Task<ActionResult<ApiResponse<LiveJoinDto>>> Join(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<LiveJoinDto>.Ok(await service.JoinAsync(Kind, id, ct), correlationId: currentUser.CorrelationId));

    [HttpPost("{id:guid}/end")]
    public async Task<ActionResult<ApiResponse<LiveSessionDto>>> End(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<LiveSessionDto>.Ok(await service.EndAsync(Kind, id, ct), "Ended for everyone.", currentUser.CorrelationId));

    [HttpPost("{id:guid}/cancel")]
    public async Task<ActionResult<ApiResponse<LiveSessionDto>>> Cancel(
        Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CancelLiveSessionRequest? request,
        [FromServices] IValidator<CancelLiveSessionRequest> validator, CancellationToken ct)
    {
        request ??= new CancelLiveSessionRequest();
        await validator.ValidateAndThrowAsync(request, ct);
        return Ok(ApiResponse<LiveSessionDto>.Ok(await service.CancelAsync(Kind, id, request, ct), "Cancelled.", currentUser.CorrelationId));
    }

    /// <summary>Who was invited and who joined (host, the teacher and admins only).</summary>
    [HttpGet("{id:guid}/attendees")]
    public async Task<ActionResult<ApiResponse<LiveSessionReportDto>>> Attendees(Guid id, CancellationToken ct) =>
        Ok(ApiResponse<LiveSessionReportDto>.Ok(await service.GetReportAsync(Kind, id, ct), correlationId: currentUser.CorrelationId));

    /// <summary>Turns off one person's microphone, or everyone else's when no user is given.</summary>
    [HttpPost("{id:guid}/mute")]
    public async Task<ActionResult<ApiResponse<object>>> Mute(
        Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] MuteLiveParticipantsRequest? request, CancellationToken ct)
    {
        var muted = await service.MuteAsync(Kind, id, request ?? new MuteLiveParticipantsRequest(), ct);
        return Ok(ApiResponse<object>.Ok(new { muted }, "Microphones turned off.", currentUser.CorrelationId));
    }

    /// <summary>Takes someone out of the call; they can't join it again.</summary>
    [HttpPost("{id:guid}/participants/{userId:guid}/remove")]
    public async Task<ActionResult<ApiResponse<object>>> Remove(Guid id, Guid userId, CancellationToken ct)
    {
        await service.RemoveParticipantAsync(Kind, id, userId, ct);
        return Ok(ApiResponse<object>.Ok(new { removed = true }, "Removed from the call.", currentUser.CorrelationId));
    }
}

/// <summary>Parent–teacher video meetings (teacher or admin with the parents of one student).</summary>
[ApiController]
[Route("api/v1/meetings")]
[Authorize]
[RequiresModule(InstituteModules.ParentMeetings)]
public sealed class MeetingsController(ILiveSessionService service, ICurrentUser currentUser)
    : LiveSessionControllerBase(service, currentUser)
{
    protected override LiveSessionKind Kind => LiveSessionKind.ParentMeeting;

    /// <summary>Students the caller may book a meeting about (with how many parent accounts each has).</summary>
    [HttpGet("students")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MeetingStudentDto>>>> Students([FromQuery] string? search, CancellationToken ct) =>
        Ok(ApiResponse<IReadOnlyList<MeetingStudentDto>>.Ok(await Service.ListMeetingStudentsAsync(search, ct), correlationId: CurrentUser.CorrelationId));

    [HttpPost]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<LiveSessionDto>>> Schedule(
        [FromBody] ScheduleMeetingRequest request, [FromServices] IValidator<ScheduleMeetingRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<LiveSessionDto>.Ok(await Service.ScheduleMeetingAsync(request, ct), "Meeting booked. The parents have been told.", CurrentUser.CorrelationId));
    }
}

/// <summary>Live online classes (a teacher with the students of one section), with automatic attendance.</summary>
[ApiController]
[Route("api/v1/online-classes")]
[Authorize]
[RequiresModule(InstituteModules.OnlineClasses)]
public sealed class OnlineClassesController(ILiveSessionService service, ICurrentUser currentUser)
    : LiveSessionControllerBase(service, currentUser)
{
    protected override LiveSessionKind Kind => LiveSessionKind.OnlineClass;

    /// <summary>The classes and subjects the caller may teach online, and their timetable periods today.</summary>
    [HttpGet("options")]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<LiveClassOptionsDto>>> Options(CancellationToken ct) =>
        Ok(ApiResponse<LiveClassOptionsDto>.Ok(await Service.GetClassOptionsAsync(ct), correlationId: CurrentUser.CorrelationId));

    [HttpPost]
    [Authorize(Policy = Policies.TeacherOrAdmin)]
    public async Task<ActionResult<ApiResponse<LiveSessionDto>>> Schedule(
        [FromBody] ScheduleOnlineClassRequest request, [FromServices] IValidator<ScheduleOnlineClassRequest> validator, CancellationToken ct)
    {
        await validator.ValidateAndThrowAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created,
            ApiResponse<LiveSessionDto>.Ok(await Service.ScheduleOnlineClassAsync(request, ct), "Online class booked.", CurrentUser.CorrelationId));
    }
}

/// <summary>Live video set-up: whether it is ready, and reports from the video service.</summary>
[ApiController]
[Route("api/v1/video")]
public sealed class VideoController(ILiveSessionService service, IVideoProvider video, ILogger<VideoController> logger) : ControllerBase
{
    [HttpGet("status")]
    [Authorize]
    public ActionResult<ApiResponse<VideoStatusDto>> Status() =>
        Ok(ApiResponse<VideoStatusDto>.Ok(service.GetVideoStatus()));

    /// <summary>
    /// LiveKit webhook: people joining and leaving, calls closing. Checked with the API secret. Not rate-limited:
    /// a class of 40 sends dozens of reports within seconds.
    /// </summary>
    [HttpPost("webhooks/livekit")]
    [AllowAnonymous]
    public async Task<IActionResult> LiveKitWebhook(CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync(ct);
        var videoEvent = video.ReadWebhook(body, Request.Headers.Authorization.FirstOrDefault());
        if (videoEvent is null)
        {
            logger.LogWarning("Refused a video webhook with a missing or wrong signature.");
            return Unauthorized();
        }

        var handled = await service.HandleVideoEventAsync(videoEvent, ct);
        return Ok(new { ok = true, handled });
    }
}
