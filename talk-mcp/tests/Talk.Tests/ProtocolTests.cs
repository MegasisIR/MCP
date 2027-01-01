using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Talk.Core;
using Talk.Infrastructure;

namespace Talk.Tests;

[TestClass]
public sealed class ProtocolTests
{
    [TestMethod]
    public void NestedEnvelopeAndForwardCorrelation()
    {
        var request = ChatRequest.Json(Operation.ForwardMessage, 55, new[] { 14148748420L });
        var outer = JsonNode.Parse(ChatWire.Encode(request, "abc", "test-token"))!;
        Assert.AreEqual(3, outer["type"]!.GetValue<int>());
        Assert.IsNull(outer["peerName"]);
        var envelope = JsonNode.Parse(outer["content"]!.GetValue<string>())!;
        Assert.AreEqual("chat-server", envelope["peerName"]!.GetValue<string>());
        var inner = JsonNode.Parse(envelope["content"]!.GetValue<string>())!;
        Assert.AreEqual(22, inner["type"]!.GetValue<int>());
        Assert.AreEqual("[\"abc\"]", inner["uniqueId"]!.GetValue<string>());
        Assert.AreEqual("[14148748420]", inner["content"]!.GetValue<string>());
        Assert.AreEqual(55L, inner["subjectId"]!.GetValue<long>());
    }

    [TestMethod]
    public void MessageIdsAndNonJsonContent()
    {
        foreach (var data in new[] { "14148748420", "\"14148748420\"", """{"id":"14148748420"}""", """{"id":14148748420}""" })
            Assert.AreEqual(14148748420L, MessageService.ParseMessageId(JsonNode.Parse(data)));
        Assert.IsNull(MessageService.ParseMessageId("bad-id"));
        Assert.IsNull(MessageService.ParseMessageId(null));
        Assert.AreEqual("{broken", ChatWire.ParseMaybeJson("{broken")!.GetValue<string>());
        Assert.AreEqual("hello", ChatWire.ParseMaybeJson("hello")!.GetValue<string>());
        Assert.AreEqual(1, ChatWire.ParseMaybeJson("""{"value":1}""")!["value"]!.GetValue<int>());
    }

    [TestMethod]
    public void CaptureMasksNestedCredentials()
    {
        var inner = JsonSerializer.Serialize(new { token = "secretValue", password = "secretValue" });
        var text = CaptureRedaction.Body(JsonSerializer.Serialize(new { content = inner, other = new[] { inner } }));
        Assert.IsFalse(text.Contains("secretValue", StringComparison.Ordinal));
        Assert.IsFalse(CaptureRedaction.Body("grant_type=password&password=hunter2&x=1").Contains("hunter2", StringComparison.Ordinal));
        var headers = CaptureRedaction.Headers(new Dictionary<string, string> { ["Authorization"] = "Bearer abc", ["accept"] = "json" });
        Assert.AreEqual("<redacted>", headers["Authorization"]);
        Assert.AreEqual("json", headers["accept"]);
        Assert.IsTrue(CaptureRedaction.IsSso("https://accounts.pod.ir/oauth2/authorize"));
    }
}
