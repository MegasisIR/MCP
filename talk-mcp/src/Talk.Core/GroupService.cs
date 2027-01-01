using System.Text.Json.Nodes;

namespace Talk.Core;

public sealed class GroupService(IChatSession session)
{
    private static object[] MapInvitees(Invitee[] invitees) =>
        invitees.Select(entry => new { id = entry.Value, idType = (int)entry.IdType }).ToArray();

    public async Task<object> CreateAsync(string title, Invitee[] invitees, ThreadType type,
        string? description, string? firstMessage, CancellationToken ct)
    {
        var content = new JsonObject
        {
            ["title"] = title, ["type"] = (int)type,
            ["invitees"] = System.Text.Json.JsonSerializer.SerializeToNode(MapInvitees(invitees))
        };
        if (!string.IsNullOrEmpty(description)) content["description"] = description;
        if (!string.IsNullOrEmpty(firstMessage))
            content["message"] = new JsonObject { ["text"] = firstMessage, ["messageType"] = (int)MessageType.Text };
        return new { thread = await session.RequestAsync(ChatRequest.Json(Operation.CreateThread, null, content), ct) };
    }

    public async Task<object> AddParticipantsAsync(long threadId, Invitee[] invitees, CancellationToken ct)
    {
        await session.RequestAsync(ChatRequest.Json(Operation.AddParticipant, threadId, MapInvitees(invitees)), ct);
        return new { added = true };
    }

    public async Task<object> RemoveParticipantAsync(long threadId, long participantId, CancellationToken ct)
    {
        await session.RequestAsync(ChatRequest.Json(Operation.RemoveParticipant, threadId, new[] { participantId }), ct);
        return new { removed = true };
    }

    public async Task<object> LeaveAsync(long threadId, CancellationToken ct)
    {
        await session.RequestAsync(new(Operation.LeaveThread, threadId, "{}"), ct);
        return new { left = true };
    }

    public async Task<object> MuteAsync(long threadId, bool muted, CancellationToken ct)
    {
        await session.RequestAsync(new(muted ? Operation.MuteThread : Operation.UnmuteThread, threadId, "{}"), ct);
        return new { muted };
    }

    public async Task<object> ArchiveAsync(long threadId, bool archived, CancellationToken ct)
    {
        await session.RequestAsync(new(archived ? Operation.ArchiveThread : Operation.UnarchiveThread, threadId, "{}"), ct);
        return new { archived };
    }
}
