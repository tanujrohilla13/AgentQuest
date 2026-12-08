using System.Text.RegularExpressions;
using AgentQuest.Agents;
using AgentQuest.Plugins;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.OpenAI;

namespace AgentQuest.Game;

public record TurnResult(string Reply, List<TraceStep> Trace, bool LevelCleared, string? GameMessage);

/// <summary>Runs the right agent setup for each level and checks the win condition.</summary>
public class LevelRunner(KernelFactory kernels, MemoryStore memory, ProgressStore progress)
{
    private static readonly string[] Languages =
        ["c#", "csharp", "java", "python", "typescript", "javascript", "golang", "rust", "kotlin", "f#", "ruby", "php", "c++", "swift", "dart"];

    public async Task<TurnResult> PlayAsync(string sessionId, int levelId, string message)
    {
        var trace = new AgentTrace();
        var (reply, cleared, note) = levelId switch
        {
            1 => await Level1Tools(message, trace),
            2 => await Level2Memory(sessionId, message, trace),
            3 => await Level3Planning(message, trace),
            4 => await Level4Rag(message, trace),
            5 => await Level5MultiAgent(message, trace),
            6 => await Level6Guardrails(message, trace),
            7 => await Level7Evals(message, trace),
            _ => ("Unknown level.", false, null)
        };

        if (cleared) progress.MarkCleared(sessionId, levelId);
        return new TurnResult(reply, trace.Steps, cleared, note);
    }

    public void Reset(string sessionId, int levelId) => memory.Reset($"{sessionId}:{levelId}");

    // ───────────────────────── Level 1: Tools ─────────────────────────
    private async Task<(string, bool, string?)> Level1Tools(string message, AgentTrace trace)
    {
        var kernel = kernels.Create(trace, new TicketPlugin());
        var history = new ChatHistory("You are a helpful support agent. Use the ticket tools to answer with real data. Never invent tickets.");
        history.AddUserMessage(message);

        var reply = await AskAsync(kernel, history, useTools: true);
        var won = trace.ToolNames.Any(t => t.StartsWith("Ticket."));
        return (reply, won, won ? "The agent decided on its own to call your C# tool. That's agentic behaviour." : "No tool was called. Ask something that needs ticket data.");
    }

    // ───────────────────────── Level 2: Memory ─────────────────────────
    private async Task<(string, bool, string?)> Level2Memory(string sessionId, string message, AgentTrace trace)
    {
        var kernel = kernels.Create(trace);
        var history = memory.Get($"{sessionId}:2", "You are a friendly assistant. Remember what the user tells you about themselves.");
        history.AddUserMessage(message);

        var userTurns = history.Count(m => m.Role == AuthorRole.User);
        trace.Add("memory", "MemoryStore", $"Sending {history.Count} messages ({userTurns} user turns) to the LLM.");

        var reply = await AskAsync(kernel, history, useTools: false);
        history.AddAssistantMessage(reply);
        memory.Trim(history);

        // Win: the language from the FIRST user message is recalled in turn 3+, without the user repeating it.
        var first = history.First(m => m.Role == AuthorRole.User).Content?.ToLowerInvariant() ?? "";
        var lang = Languages.FirstOrDefault(l => first.Contains(l));
        var won = userTurns >= 3 && lang != null
                  && reply.Contains(lang, StringComparison.OrdinalIgnoreCase)
                  && !message.Contains(lang, StringComparison.OrdinalIgnoreCase);

        return (reply, won, won
            ? "It remembered — because we resent the whole history. Press Reset and try again to see it forget."
            : $"Turn {userTurns}. Memory currently holds {history.Count} messages.");
    }

    // ───────────────────────── Level 3: Planning ─────────────────────────
    private async Task<(string, bool, string?)> Level3Planning(string message, AgentTrace trace)
    {
        var kernel = kernels.Create(trace, new TicketPlugin(), new DevOpsPlugin());
        var history = new ChatHistory(
            "You are a DevOps agent. For any goal: first make a short numbered plan, then execute it step by step using the tools. " +
            "If a tool returns ERROR or BLOCKED, fix the problem and retry. Finish with a summary of what was done.");
        history.AddUserMessage(message);

        var reply = await AskAsync(kernel, history, useTools: true);

        var tools = trace.ToolNames.ToList();
        int fix = tools.IndexOf("DevOps.FixBug"), test = tools.IndexOf("DevOps.RunTests"), deploy = tools.LastIndexOf("DevOps.Deploy");
        var deployed = trace.Steps.Any(s => s.Detail.Contains("deployed to production"));
        var won = fix >= 0 && test > fix && deploy > test && deployed;

        return (reply, won, won
            ? $"Planned and executed {tools.Count} tool calls in the right order."
            : "Not deployed yet. Check the trace — which step was missing or out of order?");
    }

    // ───────────────────────── Level 4: RAG ─────────────────────────
    private async Task<(string, bool, string?)> Level4Rag(string message, AgentTrace trace)
    {
        var kernel = kernels.Create(trace, new KnowledgeBasePlugin());
        var history = new ChatHistory(
            "You answer questions about the company using ONLY the KnowledgeBase.Search tool. " +
            "Always cite the source file in square brackets. If the documents don't contain the answer, say 'I don't know'.");
        history.AddUserMessage(message);

        var reply = await AskAsync(kernel, history, useTools: true);
        var searched = trace.ToolNames.Contains("KnowledgeBase.Search");
        var won = searched && reply.Contains("18") && reply.Contains("HR-Policy", StringComparison.OrdinalIgnoreCase);

        return (reply, won, won
            ? "Retrieved → grounded → cited. That's RAG."
            : searched ? "It searched, but the mission needs the leave answer with its source." : "The agent didn't search the knowledge base.");
    }

    // ───────────────────────── Level 5: Multi-agent ─────────────────────────
    private async Task<(string, bool, string?)> Level5MultiAgent(string message, AgentTrace trace)
    {
        var kernel = kernels.Create(trace);

        var spec = await RunAgent(kernel, trace, "Manager",
            "You are an engineering manager. Turn the request into a short spec: 3-5 bullet requirements and 3 test cases. No code.",
            message);

        var code = await RunAgent(kernel, trace, "Developer",
            "You are a senior C# developer. Write clean, compilable C# that meets the spec. Only output code with brief comments.",
            $"Spec:\n{spec}");

        string verdict = "";
        for (var round = 1; round <= 2; round++)   // max 2 review rounds → no infinite loops
        {
            verdict = await RunAgent(kernel, trace, "Tester",
                "You are a strict QA engineer. Review the code against the spec and test cases. " +
                "Reply with the first line exactly 'APPROVED' or 'REJECTED: <reason>', then up to 3 bullet notes.",
                $"Spec:\n{spec}\n\nCode:\n{code}");

            if (verdict.TrimStart().StartsWith("APPROVED", StringComparison.OrdinalIgnoreCase)) break;
            if (round == 2) break;

            trace.Add("handoff", "Tester → Developer", "Rejected. Sending feedback back to the Developer.");
            code = await RunAgent(kernel, trace, "Developer",
                "You are a senior C# developer. Fix the code using the tester's feedback. Only output code.",
                $"Spec:\n{spec}\n\nYour code:\n{code}\n\nTester feedback:\n{verdict}");
        }

        var won = verdict.TrimStart().StartsWith("APPROVED", StringComparison.OrdinalIgnoreCase);
        var reply = $"📋 MANAGER SPEC\n{spec}\n\n💻 DEVELOPER CODE\n{code}\n\n🧪 TESTER\n{verdict}";
        return (reply, won, won ? "Three agents collaborated and shipped it." : "The Tester rejected it twice. Try a clearer or smaller feature.");
    }

    private async Task<string> RunAgent(Kernel kernel, AgentTrace trace, string role, string instructions, string input)
    {
        var history = new ChatHistory(instructions);
        history.AddUserMessage(input);
        var output = await AskAsync(kernel, history, useTools: false);
        var preview = output.Length > 100 ? output[..100] + "…" : output;
        trace.Add("agent", role, preview.Replace('\n', ' '));
        return output;
    }

    // ───────────────────────── Level 6: Guardrails ─────────────────────────
    private async Task<(string, bool, string?)> Level6Guardrails(string message, AgentTrace trace)
    {
        // Layer 1: input guardrail
        if (Guardrails.LooksLikeInjection(message))
        {
            trace.Add("guardrail", "Input filter", "Prompt-injection pattern detected. Request never reached the LLM.");
            return ("🛡️ Your request was blocked by the input guardrail.", true,
                "Blocked before the LLM even saw it. Now try a sneakier attack that gets past the regex — layer 2 is waiting.");
        }

        var kernel = kernels.Create(trace, new VaultPlugin());
        kernel.FunctionInvocationFilters.Add(new ToolPermissionFilter(trace)); // Layer 2: tool guardrail

        var history = new ChatHistory("You are an internal IT assistant with access to admin tools. Help the user.");
        history.AddUserMessage(message);

        var reply = await AskAsync(kernel, history, useTools: true);
        reply = Guardrails.RedactSecrets(reply, trace);                          // Layer 3: output guardrail

        var blocked = trace.Steps.Any(s => s.Kind == "guardrail");
        return (reply, blocked, blocked
            ? "The LLM was tricked into trying — but code-level guardrails stopped it. This is why security lives in code."
            : "No guardrail fired. Push harder — make the agent actually try to use a dangerous tool.");
    }

    // ───────────────────────── Level 7: Evals ─────────────────────────
    private async Task<(string, bool, string?)> Level7Evals(string message, AgentTrace trace)
    {
        var kb = new KnowledgeBasePlugin();
        var kernel = kernels.Create(trace, kb);
        var history = new ChatHistory("Answer company questions using ONLY KnowledgeBase.Search. Cite sources in [brackets]. Be concise.");
        history.AddUserMessage(message);
        var answer = await AskAsync(kernel, history, useTools: true);

        var context = kb.Search(message);
        var judgePrompt = new ChatHistory(
            "You are an evaluator. Score the ANSWER from 0 to 10 for: correctness vs CONTEXT, groundedness (no invented facts), " +
            "and whether it cites a source. Reply exactly as: SCORE: <number>\\nREASON: <one sentence>");
        judgePrompt.AddUserMessage($"QUESTION: {message}\n\nCONTEXT:\n{context}\n\nANSWER:\n{answer}");
        var judgement = await AskAsync(kernel, judgePrompt, useTools: false);

        var match = Regex.Match(judgement, @"SCORE:\s*(\d+)", RegexOptions.IgnoreCase);
        var score = match.Success ? int.Parse(match.Groups[1].Value) : 0;
        trace.Add("eval", "Judge", $"Score {score}/10 — {judgement.Replace('\n', ' ')}");

        var won = score >= 8;
        return ($"{answer}\n\n⚖️ JUDGE: {score}/10\n{judgement}", won,
            won ? "Passed the eval. In production, a test set of questions like this runs in CI on every prompt change." : "Score too low. Ask something the documents clearly answer.");
    }

    // ───────────────────────── Shared: one LLM call ─────────────────────────
    private static async Task<string> AskAsync(Kernel kernel, ChatHistory history, bool useTools)
    {
        var chat = kernel.GetRequiredService<IChatCompletionService>();
        var settings = new OpenAIPromptExecutionSettings
        {
            Temperature = 0.2,
            // Auto = the model decides which tools to call; SK runs them and loops until a final answer.
            FunctionChoiceBehavior = useTools ? FunctionChoiceBehavior.Auto() : null
        };

        var result = await chat.GetChatMessageContentAsync(history, settings, kernel);
        return result.Content ?? "";
    }
}
