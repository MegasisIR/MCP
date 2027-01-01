using System.Text.Json.Nodes;

namespace Talk.Core;

public sealed class ContactService(IChatSession session)
{
    public async Task<object> AddAsync(string? username, string? cellphone, string? firstName, string? lastName, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(username) && string.IsNullOrEmpty(cellphone))
            throw new TalkException("Give a username or a cellphone number.");
        var contact = new JsonObject();
        if (!string.IsNullOrEmpty(username)) contact["username"] = username;
        if (!string.IsNullOrEmpty(cellphone)) contact["cellphoneNumber"] = cellphone;
        if (!string.IsNullOrEmpty(firstName)) contact["firstName"] = firstName;
        if (!string.IsNullOrEmpty(lastName)) contact["lastName"] = lastName;
        await session.RequestAsync(ChatRequest.Json(Operation.AddContacts, null, new[] { contact }), ct);
        return new { added = true };
    }

    public async Task<object> BlockAsync(long userId, bool blocked, CancellationToken ct)
    {
        await session.RequestAsync(new(blocked ? Operation.Block : Operation.Unblock, userId, "{}"), ct);
        return new { blocked };
    }
}
