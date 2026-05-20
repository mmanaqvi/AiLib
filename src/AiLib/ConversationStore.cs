using System.Collections.Concurrent;
using System.Text;

namespace AiLib;

/// <summary>A message in a conversation.</summary>
public class ConversationMessage
{
    public string Role { get; set; } = ""; // "user" or "assistant"
    public string Content { get; set; } = "";
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

/// <summary>A conversation session with history.</summary>
public class ConversationSession
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public List<ConversationMessage> Messages { get; set; } = [];
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastActivity { get; set; } = DateTime.UtcNow;
    public string? ProfileId { get; set; }
    public List<string> Topics { get; set; } = [];
}

/// <summary>
/// Server-side conversation memory. Maintains session state so RAG can
/// retrieve relevant past conversations and context persists across messages.
/// </summary>
public class ConversationStore
{
    private readonly ConcurrentDictionary<string, ConversationSession> _sessions = new();
    private readonly int _maxMessages;
    private readonly TimeSpan _sessionTimeout;

    public ConversationStore(int maxMessagesPerSession = 50, TimeSpan? sessionTimeout = null)
    {
        _maxMessages = maxMessagesPerSession;
        _sessionTimeout = sessionTimeout ?? TimeSpan.FromHours(2);
    }

    public ConversationSession GetOrCreate(string sessionId)
    {
        CleanExpired();
        return _sessions.GetOrAdd(sessionId, _ => new ConversationSession { Id = sessionId });
    }

    public void AddMessage(string sessionId, string role, string content)
    {
        var session = GetOrCreate(sessionId);
        session.Messages.Add(new ConversationMessage { Role = role, Content = content });
        session.LastActivity = DateTime.UtcNow;

        if (session.Messages.Count > _maxMessages)
            session.Messages = session.Messages.Skip(session.Messages.Count - _maxMessages).ToList();
    }

    /// <summary>Build context string from conversation history for injection into prompts.</summary>
    public string BuildContext(string sessionId, int lastN = 8)
    {
        if (!_sessions.TryGetValue(sessionId, out var session)) return "";
        var recent = session.Messages.TakeLast(lastN);
        var sb = new StringBuilder();
        foreach (var msg in recent)
            sb.AppendLine($"{msg.Role}: {(msg.Content.Length > 200 ? msg.Content[..200] + "..." : msg.Content)}");
        return sb.ToString();
    }

    public ConversationSession? GetSession(string sessionId) =>
        _sessions.TryGetValue(sessionId, out var s) ? s : null;

    public List<ConversationSession> GetActiveSessions() =>
        _sessions.Values.Where(s => DateTime.UtcNow - s.LastActivity < _sessionTimeout).ToList();

    void CleanExpired()
    {
        var expired = _sessions.Where(kvp => DateTime.UtcNow - kvp.Value.LastActivity > _sessionTimeout).ToList();
        foreach (var kvp in expired) _sessions.TryRemove(kvp.Key, out _);
    }
}
