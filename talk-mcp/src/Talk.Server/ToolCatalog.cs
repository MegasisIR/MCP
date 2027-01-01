using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Talk.Core;
using Talk.Infrastructure;

namespace Talk.Server;

internal static class ToolCatalog
{
    private const long MaxId = 9007199254740991;
    private const string Confirmation = "WRITE — sends a real change to other people. Show the user the exact target and text, then call again with confirm:true. Requires TALK_ALLOW_WRITES=1.";
    private static readonly ToolAnnotations Read = new() { ReadOnlyHint = true, OpenWorldHint = true };
    private static readonly ToolAnnotations Reconnect = new()
        { ReadOnlyHint = false, OpenWorldHint = true, IdempotentHint = true, DestructiveHint = false };
    private static readonly ToolAnnotations Write = new()
        { ReadOnlyHint = false, OpenWorldHint = true, IdempotentHint = false, DestructiveHint = false };
    private static readonly ToolAnnotations Destructive = new()
        { ReadOnlyHint = false, OpenWorldHint = true, IdempotentHint = false, DestructiveHint = true };

    public static McpServerPrimitiveCollection<McpServerTool> Create(IServiceProvider services)
    {
        var settings = services.GetRequiredService<TalkSettings>();
        var auth = services.GetRequiredService<TalkAuth>();
        var conversations = services.GetRequiredService<ConversationService>();
        var messages = services.GetRequiredService<MessageService>();
        var groups = services.GetRequiredService<GroupService>();
        var contacts = services.GetRequiredService<ContactService>();
        var logger = services.GetRequiredService<ILogger<TalkTool>>();
        var tools = new McpServerPrimitiveCollection<McpServerTool>();

        void Add(string name, string title, string description, ToolAnnotations annotations, object fields,
            string[] required, Func<ToolArguments, CancellationToken, Task<object>> action)
        {
            var properties = JsonSerializer.SerializeToNode(fields)!.AsObject();
            if (annotations == Write || annotations == Destructive)
                properties["confirm"] = Flag("Must be true; only after the user approved this exact change.");
            var schema = new JsonObject { ["type"] = "object", ["properties"] = properties };
            if (required.Length > 0) schema["required"] = JsonSerializer.SerializeToNode(required);
            if (properties.Count > 0) schema["$schema"] = "https://json-schema.org/draft/2020-12/schema";
            tools.Add(new TalkTool(new Tool
            {
                Name = name, Title = title, Description = description, Annotations = annotations,
                InputSchema = JsonSerializer.SerializeToElement(schema)
            }, settings, logger, action));
        }

        Add("talk_auth_status", "Talk session status",
            "Reports whether a saved Talk session can mint an access token (never prints the token). Call this first when any other tool fails with an auth error.",
            Read, new { }, [],
            (args, ct) => auth.StatusAsync(ct));

        Add("talk_me", "My Talk profile",
            "Returns the signed-in user and confirms the chat socket is connected. Use it as a health check before a batch of calls.",
            Read, new { }, [],
            (args, ct) => conversations.MeAsync(ct));

        Add("talk_reconnect", "Drop and reopen the chat socket",
            "Closes the cached socket and mints a fresh token on the next call. Use after the session changes or a tool reports a closed socket.",
            Reconnect, new { }, [],
            (args, ct) => conversations.ReconnectAsync(ct));

        Add("talk_threads", "List conversations",
            "Lists the user's conversations (groups and direct chats) with id, title, last message and unread count. Call this before any thread-scoped tool to resolve the thread id.",
            Read, new
            {
                count = Integer(1, 100, "How many threads (default 25)."),
                offset = Integer(0, MaxId, "Paging offset (default 0)."),
                archived = Flag("List archived threads instead of active ones."),
                name = Text("Filter by thread name.")
            }, [],
            (args, ct) => conversations.ThreadsAsync(args.Count(25), args.Offset, args.Flag("archived"), args.Text("name"), ct));

        Add("talk_history", "Read a conversation",
            "Reads messages of one thread, newest first by default, each with sender, time and text. Use message ids from here for reply, edit, delete and react.",
            Read, new
            {
                threadId = Id("Chat thread id (from talk_threads)."),
                count = Integer(1, 100, "How many messages (default 20)."),
                offset = Integer(0, MaxId, "Paging offset (default 0)."),
                order = Choice("Newest first (desc, default) or oldest first (asc).", "asc", "desc")
            }, ["threadId"],
            (args, ct) => conversations.HistoryAsync(args.ThreadId, args.Count(20), args.Offset, args.Text("order") ?? "desc", ct));

        Add("talk_participants", "List thread members",
            "Lists the members of a thread with their chat id, username and display name. Needed to resolve participant ids for removal.",
            Read, new
            {
                threadId = Id("Chat thread id (from talk_threads)."),
                count = Integer(1, 200),
                offset = Integer(0, MaxId)
            }, ["threadId"],
            (args, ct) => conversations.ParticipantsAsync(args.ThreadId, args.Count(50), args.Offset, ct));

        Add("talk_contacts", "Search contacts",
            "Searches the contact list by name, username or cellphone fragment. Use it to resolve a person to a username before creating a group or a contact.",
            Read, new
            {
                query = Text("Name, username or cellphone fragment.", true),
                size = Integer(1, 50, "How many matches (default 20).")
            }, ["query"],
            (args, ct) => conversations.ContactsAsync(args.Text("query")!, args.Size, ct));

        Add("talk_search", "Search messages",
            "Server-side search across the user's messages. Returns matching messages with their thread, message id and text.",
            Read, new
            {
                query = Text("Search text.", true),
                size = Integer(1, 50),
                offset = Integer(0, MaxId)
            }, ["query"],
            (args, ct) => conversations.SearchAsync(args.Text("query")!, args.Size, args.Offset, ct));

        Add("talk_reactions", "List reactions on a message",
            "Lists the reactions (and their ids) on one message, so a reaction can be replaced or removed by id.",
            Read, new
            {
                threadId = Id("Chat thread id (from talk_threads)."),
                messageId = Id("Message id inside the thread (from talk_history).")
            }, ["threadId", "messageId"],
            (args, ct) => conversations.ReactionsAsync(args.ThreadId, args.MessageId, ct));

        Add("talk_send_image", "Send an image",
            $"Uploads a local image to PodSpace and sends it into a thread as a picture message, with an optional caption. {Confirmation} Say which file, which thread, and the caption before asking.",
            Write, new
            {
                threadId = Id("Chat thread id (from talk_threads)."),
                filePath = Text("Absolute path to a local image (png, jpg, jpeg, gif, webp, bmp).", true),
                caption = Text("Optional caption shown with the picture.")
            }, ["threadId", "filePath"],
            (args, ct) => messages.SendImageAsync(args.ThreadId, args.Text("filePath")!, args.Text("caption"), ct));

        Add("talk_send_message", "Send a message",
            $"Sends a text message to a thread. {Confirmation} Draft the text with the persian-message skill when the recipient is Persian-speaking.",
            Write, new
            {
                threadId = Id("Chat thread id (from talk_threads)."),
                text = Text("Exact message text to send.", true)
            }, ["threadId", "text"],
            (args, ct) => messages.SendAsync(args.ThreadId, args.Text("text")!, ct));

        Add("talk_reply", "Reply to a message",
            $"Replies to one message in a thread, quoting it. {Confirmation}",
            Write, new
            {
                threadId = Id("Chat thread id (from talk_threads)."),
                messageId = Id("Message id inside the thread (from talk_history)."),
                text = Text("Exact reply text.", true)
            }, ["threadId", "messageId", "text"],
            (args, ct) => messages.ReplyAsync(args.ThreadId, args.MessageId, args.Text("text")!, ct));

        Add("talk_edit_message", "Edit a message",
            $"Replaces the text of a message the user sent. {Confirmation}",
            Write, new
            {
                threadId = Id("Chat thread id (from talk_threads)."),
                messageId = Id("Message id inside the thread (from talk_history)."),
                text = Text("Replacement text.", true)
            }, ["threadId", "messageId", "text"],
            (args, ct) => messages.EditAsync(args.MessageId, args.Text("text")!, ct));

        Add("talk_delete_message", "Delete a message",
            $"Deletes a message for the user or for everyone. {Confirmation}",
            Destructive, new
            {
                threadId = Id("Chat thread id (from talk_threads)."),
                messageId = Id("Message id inside the thread (from talk_history)."),
                forEveryone = Flag("Delete for all members (default false — only for the user).")
            }, ["threadId", "messageId"],
            (args, ct) => messages.DeleteAsync(args.MessageId, args.Flag("forEveryone"), ct));

        Add("talk_forward_message", "Forward a message",
            $"Forwards one message into another thread. {Confirmation}",
            Write, new
            {
                threadId = Id("Thread the message currently lives in."),
                messageId = Id("Message id inside the thread (from talk_history)."),
                targetThreadId = Id("Thread to forward into.")
            }, ["threadId", "messageId", "targetThreadId"],
            (args, ct) => messages.ForwardAsync(args.MessageId, args.Number("targetThreadId")!.Value, ct));

        Add("talk_react", "React to a message",
            $"Adds or removes a reaction on a message. Reaction ids come from talk_reactions. {Confirmation}",
            Write, new
            {
                threadId = Id("Chat thread id (from talk_threads)."),
                messageId = Id("Required when adding."),
                reaction = Integer(-MaxId, MaxId, "Reaction code to add."),
                removeReactionId = Integer(-MaxId, MaxId, "Reaction id to remove (from talk_reactions).")
            }, ["threadId"],
            (args, ct) => messages.ReactAsync(args.ThreadId, args.Number("messageId"), args.Number("reaction"), args.Number("removeReactionId"), ct));

        Add("talk_create_group", "Create a group",
            $"Creates a group thread with an optional first message. {Confirmation}",
            Write, new
            {
                title = Text("Group title.", true),
                invitees = Invitees("Members to invite."),
                type = Choice("Defaults to OWNER_GROUP.", "NORMAL", "OWNER_GROUP", "PUBLIC_GROUP", "CHANNEL"),
                description = Text(""),
                firstMessage = Text("Optional opening message.")
            }, ["title", "invitees"],
            (args, ct) => groups.CreateAsync(args.Text("title")!, args.Invitees, args.EnumValue("type", ThreadType.OWNER_GROUP),
                args.Text("description"), args.Text("firstMessage"), ct));

        Add("talk_add_participants", "Add members to a thread",
            $"Adds members to an existing group. {Confirmation}",
            Write, new
            {
                threadId = Id("Chat thread id (from talk_threads)."),
                invitees = Invitees()
            }, ["threadId", "invitees"],
            (args, ct) => groups.AddParticipantsAsync(args.ThreadId, args.Invitees, ct));

        Add("talk_remove_participant", "Remove a member from a thread",
            $"Removes one member from a group. Participant ids come from talk_participants. {Confirmation}",
            Destructive, new
            {
                threadId = Id("Chat thread id (from talk_threads)."),
                participantId = Id("Chat participant id (not the core user id).")
            }, ["threadId", "participantId"],
            (args, ct) => groups.RemoveParticipantAsync(args.ThreadId, args.Number("participantId")!.Value, ct));

        Add("talk_leave_thread", "Leave a thread",
            $"Leaves a group thread. {Confirmation}",
            Destructive, new
            {
                threadId = Id("Chat thread id (from talk_threads).")
            }, ["threadId"],
            (args, ct) => groups.LeaveAsync(args.ThreadId, ct));

        Add("talk_mute_thread", "Mute or unmute a thread",
            $"Mutes or unmutes notifications for a thread. {Confirmation}",
            Write, new
            {
                threadId = Id("Chat thread id (from talk_threads)."),
                muted = Flag()
            }, ["threadId", "muted"],
            (args, ct) => groups.MuteAsync(args.ThreadId, args.Flag("muted"), ct));

        Add("talk_archive_thread", "Archive or unarchive a thread",
            $"Moves a thread in or out of the archive. {Confirmation}",
            Write, new
            {
                threadId = Id("Chat thread id (from talk_threads)."),
                archived = Flag()
            }, ["threadId", "archived"],
            (args, ct) => groups.ArchiveAsync(args.ThreadId, args.Flag("archived"), ct));

        Add("talk_add_contact", "Add a contact",
            $"Adds someone to the contact list. {Confirmation}",
            Write, new
            {
                username = Text(""),
                cellphone = Text("Iranian mobile, e.g. 09121234567."),
                firstName = Text(""),
                lastName = Text("")
            }, [],
            (args, ct) => contacts.AddAsync(args.Text("username"), args.Text("cellphone"), args.Text("firstName"), args.Text("lastName"), ct));

        Add("talk_block_contact", "Block or unblock a user",
            $"Blocks or unblocks a user by chat id. {Confirmation}",
            Destructive, new
            {
                userId = Id(""),
                blocked = Flag()
            }, ["userId", "blocked"],
            (args, ct) => contacts.BlockAsync(args.Number("userId")!.Value, args.Flag("blocked"), ct));

        return tools;
    }

    private static JsonObject Field(string type, string description)
    {
        var result = new JsonObject { ["type"] = type };
        if (description.Length > 0) result["description"] = description;
        return result;
    }

    private static JsonObject Id(string description)
    {
        var field = Field("integer", description);
        field["exclusiveMinimum"] = 0;
        field["maximum"] = MaxId;
        return field;
    }

    private static JsonObject Integer(long minimum, long maximum, string description = "")
    {
        var field = Field("integer", description);
        field["minimum"] = minimum;
        field["maximum"] = maximum;
        return field;
    }

    private static JsonObject Flag(string description = "") => Field("boolean", description);

    private static JsonObject Text(string description, bool nonEmpty = false)
    {
        var field = Field("string", description);
        if (nonEmpty) field["minLength"] = 1;
        return field;
    }

    private static JsonObject Choice(string description, params string[] names)
    {
        var field = Field("string", description);
        field["enum"] = JsonSerializer.SerializeToNode(names);
        return field;
    }

    private static JsonObject Invitees(string description = "")
    {
        var field = Field("array", description);
        field["minItems"] = 1;
        field["items"] = JsonSerializer.SerializeToNode(new
        {
            type = "object",
            properties = new
            {
                value = Text("Username, cellphone, sso id, chat id or core user id.", true),
                idType = Choice("How to interpret value; defaults to USERNAME.", Enum.GetNames<InviteeIdType>())
            },
            required = new[] { "value" }
        });
        return field;
    }
}
