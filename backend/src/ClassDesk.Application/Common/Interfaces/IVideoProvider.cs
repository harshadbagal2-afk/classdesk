namespace ClassDesk.Application.Common.Interfaces;

/// <summary>What one person may send in a call. Everyone can see and hear the others.</summary>
public sealed record VideoJoinGrant(bool Camera, bool Microphone, bool ScreenShare, bool Chat);

/// <summary>Limits for one call on the video service.</summary>
/// <param name="EmptyTimeoutSeconds">Close the call if nobody joins within this time.</param>
/// <param name="DepartureTimeoutSeconds">Close the call this long after the last person leaves.</param>
public sealed record VideoRoomOptions(int MaxParticipants, int EmptyTimeoutSeconds, int DepartureTimeoutSeconds);

/// <summary>Something the video service reported (someone joined or left, a call closed).</summary>
/// <param name="Type">The video service's event name, e.g. <c>participant_joined</c>, <c>room_finished</c>.</param>
/// <param name="Identity">The person, for join/leave events (ClassDesk uses the user id).</param>
public sealed record VideoEvent(string Type, string RoomName, string? Identity, DateTime OccurredAtUtc, string? EventId);

public static class VideoEventTypes
{
    public const string RoomStarted = "room_started";
    public const string RoomFinished = "room_finished";
    public const string ParticipantJoined = "participant_joined";
    public const string ParticipantLeft = "participant_left";
    public const string ParticipantConnectionAborted = "participant_connection_aborted";
}

/// <summary>
/// The live video service (LiveKit Cloud or a self-hosted LiveKit server). Audio and video travel through it;
/// ClassDesk decides who may join and hands out short-lived join passes.
/// </summary>
public interface IVideoProvider
{
    /// <summary>False until the video service's address and keys are set in the server settings.</summary>
    bool IsConfigured { get; }

    /// <summary>The address the website and app connect to (wss://…).</summary>
    string ServerUrl { get; }

    /// <summary>A signed join pass for one person and one call.</summary>
    string CreateJoinToken(string roomName, string identity, string displayName, string? metadata, VideoJoinGrant grant, TimeSpan validFor);

    /// <summary>Creates the call ahead of the first person joining, with its limits.</summary>
    Task CreateRoomAsync(string roomName, VideoRoomOptions options, CancellationToken ct = default);

    /// <summary>Ends the call for everyone in it. No error when it is already closed.</summary>
    Task CloseRoomAsync(string roomName, CancellationToken ct = default);

    /// <summary>Takes one person out of the call.</summary>
    Task RemoveParticipantAsync(string roomName, string identity, CancellationToken ct = default);

    /// <summary>Turns off the microphone of the given people (everyone but <paramref name="exceptIdentity"/> when null).</summary>
    /// <returns>How many microphones were turned off.</returns>
    Task<int> MuteMicrophonesAsync(string roomName, string? identity, string? exceptIdentity, CancellationToken ct = default);

    /// <summary>Checks that a webhook came from the video service and reads it. Null when the signature is wrong.</summary>
    VideoEvent? ReadWebhook(string body, string? authorizationHeader);
}
