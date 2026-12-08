using System.Collections.Concurrent;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AgentQuest.Agents;

/// <summary>
/// Level 2 — Memory. LLMs are stateless: they only "remember" what you send them again.
/// Short-term memory = the chat history we resend each turn.
/// In production you'd keep this in Redis (with a TTL) instead of process memory,
/// and trim/summarize old messages to stay inside the context window.
/// </summary>
public class MemoryStore
{
    private const int MaxMessages = 20;
    private readonly ConcurrentDictionary<string, ChatHistory> _sessions = new();

    public ChatHistory Get(string sessionKey, string systemPrompt) =>
        _sessions.GetOrAdd(sessionKey, _ => new ChatHistory(systemPrompt));

    public void Trim(ChatHistory history)
    {
        // Keep the system prompt (index 0) + the most recent messages.
        while (history.Count > MaxMessages) history.RemoveAt(1);
    }

    public void Reset(string sessionKey) => _sessions.TryRemove(sessionKey, out _);
}
