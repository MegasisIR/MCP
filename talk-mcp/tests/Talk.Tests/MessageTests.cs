using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Talk.Core;
using Talk.Infrastructure;

namespace Talk.Tests;

[TestClass]
public sealed class MessageTests
{
    [TestMethod]
    public async Task PictureUsesThreadGroupAndPodSpaceMetadata()
    {
        var session = new StubSession();
        var settings = new TalkSettings(key => key switch
        {
            "TALK_TOKEN" => "fake-token",
            "TALK_BASE_URL" => "https://talk.example",
            "TALK_CONFIG_DIR" => Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")),
            _ => null
        });
        using var http = new HttpClient(new UploadHandler());
        var auth = new TalkAuth(settings, new SessionFiles(settings), http);
        var messages = new MessageService(session, new ConversationService(session), new PodSpace(auth, http));
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
        try
        {
            await File.WriteAllBytesAsync(file, [1, 2, 3]);
            await messages.SendImageAsync(42, file, "تصویر", CancellationToken.None);
            var request = session.Requests[1];
            Assert.AreEqual(42L, request.SubjectId);
            Assert.AreEqual("تصویر", request.Content);
            var wire = JsonNode.Parse(ChatWire.Encode(request, "abc", "fake-token"))!;
            var envelope = JsonNode.Parse(wire["content"]!.GetValue<string>())!;
            var inner = JsonNode.Parse(envelope["content"]!.GetValue<string>())!;
            Assert.AreEqual("7", inner["messageType"]!.GetValue<string>());
            var metadata = JsonNode.Parse(inner["metadata"]!.GetValue<string>())!;
            Assert.AreEqual("image-hash", metadata["fileHash"]!.GetValue<string>());
            Assert.AreEqual("parent", metadata["file"]!["parentHash"]!.GetValue<string>());
            Assert.AreEqual(123, metadata["file"]!["actualHeight"]!.GetValue<int>());
            Assert.AreEqual("https://files.example/api/v2/images/image-hash?checkUserGroupAccess=true",
                metadata["file"]!["link"]!.GetValue<string>());
        }
        finally { File.Delete(file); }
    }

    [TestMethod]
    public async Task ReplyQuotesHistoryAndRejectsMissingMessage()
    {
        var session = new StubSession();
        var messages = new MessageService(session, new ConversationService(session), null!);
        await messages.ReplyAsync(42, 17, "پاسخ", CancellationToken.None);
        var history = JsonNode.Parse(session.Requests[0].Content!)!;
        Assert.AreEqual(50, history["count"]!.GetValue<int>());
        var quote = JsonNode.Parse(session.Requests[1].Metadata!)!["replyInfo"]!;
        Assert.AreEqual(17, quote["repliedToMessageId"]!.GetValue<int>());
        Assert.AreEqual("سلام", quote["message"]!.GetValue<string>());
        Assert.AreEqual(0, quote["repliedToMessageTimeNanos"]!.GetValue<int>());
        Assert.AreEqual("{}", quote["metadata"]!.GetValue<string>());
        await Assert.ThrowsExactlyAsync<TalkException>(() => messages.ReplyAsync(42, 99, "پاسخ", CancellationToken.None));
        Assert.AreEqual(3, session.Requests.Count);
    }

    private sealed class StubSession : IChatSession
    {
        public List<ChatRequest> Requests { get; } = [];
        public Task<JsonNode?> ProfileAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task ReconnectAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<JsonNode?> RequestAsync(ChatRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(JsonNode.Parse(request.Type switch
            {
                Operation.GetThreads => """[{"id":42,"userGroupHash":"group/hash"}]""",
                Operation.GetHistory => """[{"id":17,"time":123,"message":"سلام","messageType":1,"participant":{"id":4}}]""",
                Operation.Message => "\"14148748420\"",
                _ => throw new NotSupportedException()
            }));
        }
    }

    private sealed class UploadHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual("Bearer fake-token", request.Headers.Authorization!.ToString());
            if (request.Method == HttpMethod.Get)
                return new() { Content = new StringContent("""{"result":{"socketAddress":"wss://chat.example","podSpaceUrl":"https://files.example/"}}""") };
            Assert.AreEqual("https://files.example/api/usergroups/group%2Fhash/images", request.RequestUri!.AbsoluteUri);
            var form = (MultipartFormDataContent)request.Content!;
            var fields = form.ToDictionary(part => part.Headers.ContentDisposition!.Name!.Trim('"'));
            Assert.AreEqual("image/png", fields["file"].Headers.ContentType!.MediaType);
            Assert.AreEqual("42", await fields["threadId"].ReadAsStringAsync(cancellationToken));
            Assert.AreEqual("3", await fields["fileSize"].ReadAsStringAsync(cancellationToken));
            Assert.IsTrue(Guid.TryParse(await fields["uniqueId"].ReadAsStringAsync(cancellationToken), out _));
            return new() { Content = new StringContent("""{"result":{"hash":"image-hash","parentHash":"parent","size":3,"actualHeight":123}}""") };
        }
    }
}
