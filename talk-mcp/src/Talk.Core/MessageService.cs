using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Talk.Core;

public sealed class MessageService(IChatSession session, ConversationService conversations, IImageStore images)
{
    public static long? ParseMessageId(JsonNode? result)
    {
        if (result is JsonObject obj) return ParseMessageId(obj["id"]);
        if (result is not JsonValue value) return null;
        if (value.TryGetValue<long>(out var number)) return number;
        return value.TryGetValue<string>(out var text) &&
            long.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out number) ? number : null;
    }

    public Task<object> SendAsync(long threadId, string text, CancellationToken ct) =>
        SendTextAsync(threadId, text, "{}", ct);

    public async Task<object> ReplyAsync(long threadId, long messageId, string text, CancellationToken ct)
    {
        var original = await conversations.FindMessageAsync(threadId, messageId, ct);
        var replyInfo = new JsonObject
        {
            ["repliedToMessageId"] = original["id"]?.DeepClone(),
            ["repliedToMessageTimeNanos"] = original["timeNanos"]?.DeepClone() ?? 0,
            ["metadata"] = original["metadata"]?.DeepClone() ?? "{}",
            ["systemMetadata"] = original["systemMetadata"]?.DeepClone()
        };
        if (original.TryGetPropertyValue("time", out var time)) replyInfo["repliedToMessageTime"] = time?.DeepClone();
        foreach (var key in new[] { "message", "messageType", "participant" })
            if (original.TryGetPropertyValue(key, out var field)) replyInfo[key] = field?.DeepClone();
        return await SendTextAsync(threadId, text, JsonSerializer.Serialize(new { replyInfo }), ct);
    }

    private async Task<object> SendTextAsync(long threadId, string text, string metadata, CancellationToken ct)
    {
        var result = await session.RequestAsync(new(Operation.Message, threadId, text, MessageType.Text, metadata), ct);
        return new { messageId = ParseMessageId(result) };
    }

    public async Task<object> SendImageAsync(long threadId, string filePath, string? caption, CancellationToken ct)
    {
        var userGroupHash = await conversations.GetGroupHashAsync(threadId, ct);
        var image = await images.UploadAsync(filePath, userGroupHash, threadId, ct);
        var request = new ChatRequest(Operation.Message, threadId, caption ?? "", MessageType.PodSpacePicture, PictureMetadata(image));
        var result = await session.RequestAsync(request, ct);
        return new { messageId = ParseMessageId(result), fileHash = image.Hash, userGroupHash };
    }

    private static string PictureMetadata(UploadedImage image)
    {
        var file = new JsonObject
        {
            ["name"] = image.Name, ["fileHash"] = image.Hash, ["hashCode"] = image.Hash,
            ["size"] = image.Size,
            ["link"] = $"{image.BaseUrl.TrimEnd('/')}/api/v2/images/{image.Hash}?checkUserGroupAccess=true"
        };
        if (image.ParentHash != null) file["parentHash"] = image.ParentHash;
        if (image.ActualHeight > 0) file["actualHeight"] = image.ActualHeight;
        if (image.ActualWidth > 0) file["actualWidth"] = image.ActualWidth;
        return JsonSerializer.Serialize(new { name = image.Name, fileHash = image.Hash, file });
    }

    public async Task<object> EditAsync(long messageId, string text, CancellationToken ct)
    {
        await session.RequestAsync(new(Operation.EditMessage, messageId, text, MessageType.Text), ct);
        return new { edited = true };
    }

    public async Task<object> DeleteAsync(long messageId, bool forEveryone, CancellationToken ct)
    {
        await session.RequestAsync(ChatRequest.Json(Operation.DeleteMessage, messageId, new { deleteForAll = forEveryone }), ct);
        return new { deleted = true };
    }

    public async Task<object> ForwardAsync(long messageId, long targetThreadId, CancellationToken ct)
    {
        await session.RequestAsync(ChatRequest.Json(Operation.ForwardMessage, targetThreadId, new[] { messageId }), ct);
        return new { forwarded = true };
    }

    public async Task<object> ReactAsync(long threadId, long? messageId, long? reaction, long? removeReactionId, CancellationToken ct)
    {
        if (removeReactionId is not null and not 0)
        {
            await session.RequestAsync(ChatRequest.Json(Operation.RemoveReaction, threadId, new { reactionId = removeReactionId }), ct);
            return new { removed = true };
        }
        if (messageId is null || reaction is null)
            throw new TalkException("Give messageId + reaction to add, or removeReactionId to remove.");
        await session.RequestAsync(ChatRequest.Json(Operation.AddReaction, threadId, new { messageId, reaction }), ct);
        return new { reacted = true };
    }
}
