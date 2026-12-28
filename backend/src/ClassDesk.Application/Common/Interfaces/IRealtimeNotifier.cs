namespace ClassDesk.Application.Common.Interfaces;

public interface IRealtimeNotifier
{
    Task BroadcastToGroupAsync(string groupName, string eventName, object payload, CancellationToken ct = default);
}
