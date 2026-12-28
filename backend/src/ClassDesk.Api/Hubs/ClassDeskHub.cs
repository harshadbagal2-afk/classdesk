using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace ClassDesk.Api.Hubs;

/// <summary>
/// Real-time hub for upcoming live exam monitoring (violations/heartbeats)
/// and live QR-code attendance check-in feeds (Phases 3 and 6).
/// </summary>
[Authorize]
public sealed class ClassDeskHub : Hub
{
    public Task JoinGroup(string groupName) => Groups.AddToGroupAsync(Context.ConnectionId, groupName);

    public Task LeaveGroup(string groupName) => Groups.RemoveFromGroupAsync(Context.ConnectionId, groupName);
}
