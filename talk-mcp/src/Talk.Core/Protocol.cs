using System.Text.Json;
using System.Text.Json.Nodes;

namespace Talk.Core;

public enum Operation
{
    CreateThread = 1, Message = 2, Sent = 3, Delivery = 4, Seen = 5, Ping = 6,
    Block = 7, Unblock = 8, LeaveThread = 9, AddParticipant = 11, GetStatus = 12,
    GetContacts = 13, GetThreads = 14, GetHistory = 15, RemoveParticipant = 18,
    MuteThread = 19, UnmuteThread = 20, ForwardMessage = 22, UserInfo = 23,
    GetBlocked = 25, ThreadParticipants = 27, EditMessage = 28, DeleteMessage = 29,
    ThreadInfoUpdated = 30, SpamPvThread = 41, ClearHistory = 44, PinThread = 48,
    UnpinThread = 49, PinMessage = 50, UnpinMessage = 51, Search = 105,
    ContinueSearch = 106, ExportChat = 152, AddContacts = 200, RemoveContacts = 201,
    ArchiveThread = 223, UnarchiveThread = 224, AddReaction = 239, ReplaceReaction = 240,
    RemoveReaction = 241, ReactionList = 242, GetHistoryByMessageIdRange = 256, Error = 999
}

public enum MessageType
{
    Text = 1, Voice = 2, Picture = 3, Video = 4, Sound = 5, File = 6,
    PodSpacePicture = 7, PodSpaceVideo = 8, PodSpaceSound = 9, PodSpaceVoice = 10,
    PodSpaceFile = 11, Link = 12, Location = 16
}

public enum InviteeIdType { SSO_ID = 1, CONTACT_ID = 2, CELLPHONE = 3, USERNAME = 4, USER_ID = 5, CORE_USER_ID = 6 }
public enum ThreadType { NORMAL = 0, OWNER_GROUP = 1, PUBLIC_GROUP = 2, CHANNEL = 8 }

public sealed record Invitee(string Value, InviteeIdType IdType = InviteeIdType.USERNAME);

public sealed record ChatRequest(Operation Type, long? SubjectId = null, string? Content = null,
    MessageType? MessageType = null, string? Metadata = null)
{
    public static ChatRequest Json(Operation type, long? subjectId, object content) =>
        new(type, subjectId, JsonSerializer.Serialize(content));
}

public sealed class TalkException(string message, int? code = null) : Exception(message)
{
    public int? Code { get; } = code;
    public bool IsAuthenticationFailure => Code == 21 || Message.Contains("not authenticated", StringComparison.OrdinalIgnoreCase);
}

public interface IChatSession
{
    Task<JsonNode?> ProfileAsync(CancellationToken cancellationToken);
    Task ReconnectAsync(CancellationToken cancellationToken);
    Task<JsonNode?> RequestAsync(ChatRequest request, CancellationToken cancellationToken);
}

public interface IImageStore
{
    Task<UploadedImage> UploadAsync(string filePath, string userGroupHash, long threadId, CancellationToken cancellationToken);
}

public sealed record UploadedImage(string Hash, string Name, string? ParentHash, long Size, string BaseUrl,
    int? ActualHeight, int? ActualWidth);
