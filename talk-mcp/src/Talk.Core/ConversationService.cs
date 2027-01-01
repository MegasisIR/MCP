using System.Text.Json.Nodes;

namespace Talk.Core;

public sealed class ConversationService(IChatSession session)
{
    public async Task<object> MeAsync(CancellationToken ct) => new { me = await session.ProfileAsync(ct) };

    public async Task<object> ReconnectAsync(CancellationToken ct)
    {
        await session.ReconnectAsync(ct);
        return new { reconnected = true, me = await session.ProfileAsync(ct) };
    }

    public async Task<object> ThreadsAsync(int count, long offset, bool archived, string? name, CancellationToken ct)
    {
        var content = new JsonObject { ["count"] = count, ["offset"] = offset, ["archived"] = archived };
        if (!string.IsNullOrEmpty(name)) content["name"] = name;
        return new { threads = await ListAsync(Operation.GetThreads, null, content, ct) };
    }

    public async Task<object> HistoryAsync(long threadId, int count, long offset, string order, CancellationToken ct) =>
        new { threadId, messages = await ListAsync(Operation.GetHistory, threadId, new { count, offset, order }, ct) };

    public async Task<object> ParticipantsAsync(long threadId, int count, long offset, CancellationToken ct) =>
        new { participants = await ListAsync(Operation.ThreadParticipants, threadId, new { count, offset }, ct) };

    public async Task<object> ContactsAsync(string query, int size, CancellationToken ct) =>
        new { contacts = await ListAsync(Operation.GetContacts, null, new { query, size, offset = 0 }, ct) };

    public async Task<object> SearchAsync(string query, int size, long offset, CancellationToken ct)
    {
        var result = await session.RequestAsync(ChatRequest.Json(Operation.Search, null, new { query, size, offset }), ct);
        return new { results = result as JsonArray ?? new JsonArray(result) };
    }

    public async Task<object> ReactionsAsync(long threadId, long messageId, CancellationToken ct) =>
        new { reactions = await ListAsync(Operation.ReactionList, threadId,
            new { messageId, sticker = (object?)null, count = 50, offset = 0 }, ct) };

    public async Task<JsonObject> FindMessageAsync(long threadId, long messageId, CancellationToken ct)
    {
        var messages = await ListAsync(Operation.GetHistory, threadId, new { count = 50, offset = 0, order = "desc" }, ct);
        return messages.OfType<JsonObject>().FirstOrDefault(message => MessageService.ParseMessageId(message) == messageId)
            ?? throw new TalkException($"Message {messageId} is not in the last 50 messages of thread {threadId}; read the thread first and retry.");
    }

    public async Task<string> GetGroupHashAsync(long threadId, CancellationToken ct)
    {
        var threads = await ListAsync(Operation.GetThreads, null, new { threadIds = new[] { threadId }, count = 1, offset = 0 }, ct);
        var thread = threads.OfType<JsonObject>().FirstOrDefault()
            ?? throw new TalkException($"Thread {threadId} was not found; run talk_threads first.");
        var hash = thread["userGroupHash"]?.GetValue<string>();
        return !string.IsNullOrEmpty(hash) ? hash
            : throw new TalkException($"Thread {threadId} has no userGroupHash, so PodSpace cannot store media for it.");
    }

    private async Task<JsonArray> ListAsync(Operation type, long? subjectId, object content, CancellationToken ct) =>
        await session.RequestAsync(ChatRequest.Json(type, subjectId, content), ct) as JsonArray ?? [];
}
