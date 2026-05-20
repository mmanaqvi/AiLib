using AiLib;
using Xunit;

namespace AiLib.Tests;

public class Feature19_ConversationTests
{
    [Fact]
    public void AddMessage_CreatesSession()
    {
        var store = new ConversationStore();
        store.AddMessage("s1", "user", "Hello");

        var session = store.GetSession("s1");

        Assert.NotNull(session);
        Assert.Single(session!.Messages);
        Assert.Equal("user", session.Messages[0].Role);
        Assert.Equal("Hello", session.Messages[0].Content);
    }

    [Fact]
    public void AddMessage_MultipleMessages_InOrder()
    {
        var store = new ConversationStore();
        store.AddMessage("s1", "user", "What is HBase?");
        store.AddMessage("s1", "assistant", "HBase is a NoSQL database.");
        store.AddMessage("s1", "user", "How does it scale?");

        var session = store.GetSession("s1");

        Assert.Equal(3, session!.Messages.Count);
        Assert.Equal("user", session.Messages[0].Role);
        Assert.Equal("assistant", session.Messages[1].Role);
        Assert.Equal("user", session.Messages[2].Role);
    }

    [Fact]
    public void BuildContext_FormatsHistory()
    {
        var store = new ConversationStore();
        store.AddMessage("s1", "user", "Question?");
        store.AddMessage("s1", "assistant", "Answer.");

        var context = store.BuildContext("s1");

        Assert.Contains("user: Question?", context);
        Assert.Contains("assistant: Answer.", context);
    }

    [Fact]
    public void BuildContext_ReturnsEmpty_ForUnknownSession()
    {
        var store = new ConversationStore();
        Assert.Equal("", store.BuildContext("nonexistent"));
    }

    [Fact]
    public void BuildContext_TruncatesLongMessages()
    {
        var store = new ConversationStore();
        store.AddMessage("s1", "user", new string('x', 300));

        var context = store.BuildContext("s1");

        Assert.Contains("...", context);
        Assert.True(context.Length < 300);
    }

    [Fact]
    public void BuildContext_LimitsToLastN()
    {
        var store = new ConversationStore();
        for (int i = 1; i <= 20; i++)
            store.AddMessage("s1", "user", $"msg{i}");

        var context = store.BuildContext("s1", lastN: 3);

        Assert.Contains("msg20", context);
        Assert.Contains("msg19", context);
        Assert.Contains("msg18", context);
        Assert.DoesNotContain("msg1", context);
    }

    [Fact]
    public void Messages_TrimmedAtMax()
    {
        var store = new ConversationStore(maxMessagesPerSession: 3);
        store.AddMessage("s1", "user", "msg1");
        store.AddMessage("s1", "assistant", "msg2");
        store.AddMessage("s1", "user", "msg3");
        store.AddMessage("s1", "assistant", "msg4");

        var session = store.GetSession("s1");

        Assert.Equal(3, session!.Messages.Count);
        Assert.Equal("msg2", session.Messages[0].Content); // oldest trimmed
        Assert.Equal("msg4", session.Messages[2].Content);
    }

    [Fact]
    public void GetActiveSessions_ReturnsNonExpired()
    {
        var store = new ConversationStore(sessionTimeout: TimeSpan.FromHours(2));
        store.AddMessage("active", "user", "hi");

        var sessions = store.GetActiveSessions();

        Assert.Single(sessions);
        Assert.Equal("active", sessions[0].Id);
    }

    [Fact]
    public void GetSession_ReturnsNull_ForUnknown()
    {
        var store = new ConversationStore();
        Assert.Null(store.GetSession("unknown"));
    }

    [Fact]
    public void GetOrCreate_CreatesNewSession()
    {
        var store = new ConversationStore();
        var session = store.GetOrCreate("new-session");

        Assert.NotNull(session);
        Assert.Equal("new-session", session.Id);
        Assert.Empty(session.Messages);
    }

    [Fact]
    public void GetOrCreate_ReturnsSameSession()
    {
        var store = new ConversationStore();
        var s1 = store.GetOrCreate("x");
        var s2 = store.GetOrCreate("x");

        Assert.Same(s1, s2);
    }

    [Fact]
    public void Session_TracksLastActivity()
    {
        var store = new ConversationStore();
        store.AddMessage("s1", "user", "first");
        var before = DateTime.UtcNow;
        Thread.Sleep(10);
        store.AddMessage("s1", "user", "second");

        var session = store.GetSession("s1");

        Assert.True(session!.LastActivity >= before);
    }

    [Fact]
    public void ConversationMessage_HasTimestamp()
    {
        var store = new ConversationStore();
        var before = DateTime.UtcNow;
        store.AddMessage("s1", "user", "hi");

        var msg = store.GetSession("s1")!.Messages[0];

        Assert.True(msg.Timestamp >= before);
        Assert.True(msg.Timestamp <= DateTime.UtcNow);
    }

    // --- Builder Integration ---

    [Fact]
    public void AiService_ExposesConversationStore()
    {
        var ai = new AiServiceBuilder()
            .WithConfig(new AiProviderConfig())
            .Build();

        Assert.NotNull(ai.Conversations);
    }
}
