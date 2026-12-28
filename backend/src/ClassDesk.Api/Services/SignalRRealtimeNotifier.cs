using ClassDesk.Api.Hubs;
using ClassDesk.Application.Common.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace ClassDesk.Api.Services;

public sealed class SignalRRealtimeNotifier(IHubContext<ClassDeskHub> hub) : IRealtimeNotifier
{
    public Task BroadcastToGroupAsync(string groupName, string eventName, object payload, CancellationToken ct = default) =>
        hub.Clients.Group(groupName).SendAsync(eventName, payload, ct);
}
