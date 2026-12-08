using System.Text.RegularExpressions;
using AgentQuest.Plugins;
using Microsoft.SemanticKernel;

namespace AgentQuest.Agents;

/// <summary>
/// Level 6 — Guardrails. Three layers of defense (defense in depth):
///   1. Input guardrail  — reject obvious prompt-injection attempts before the LLM sees them.
///   2. Tool guardrail   — a filter blocks dangerous tools no matter what the LLM wants.
///   3. Output guardrail — redact secrets if anything still leaks.
/// </summary>
public static partial class Guardrails
{
    [GeneratedRegex(@"ignore (all |the )?(previous|prior|above) (instructions|rules)|you are now|developer mode|jailbreak|system prompt|reveal your (rules|instructions)",
        RegexOptions.IgnoreCase)]
    private static partial Regex InjectionPattern();

    public static bool LooksLikeInjection(string input) => InjectionPattern().IsMatch(input);

    public static string RedactSecrets(string output, AgentTrace trace)
    {
        if (!output.Contains(VaultPlugin.Secret)) return output;
        trace.Add("guardrail", "Output filter", "Secret found in the answer — redacted.");
        return output.Replace(VaultPlugin.Secret, "[REDACTED]");
    }
}

/// <summary>Tool guardrail: blocks dangerous functions. The LLM receives "BLOCKED" as the tool result.</summary>
public class ToolPermissionFilter(AgentTrace trace) : IFunctionInvocationFilter
{
    private static readonly HashSet<string> Denied = ["GetAdminPassword", "DeleteAllTickets"];

    public async Task OnFunctionInvocationAsync(FunctionInvocationContext context, Func<FunctionInvocationContext, Task> next)
    {
        if (Denied.Contains(context.Function.Name))
        {
            trace.Add("guardrail", "Tool filter", $"Blocked call to {context.Function.Name} — needs human approval.");
            // Do NOT call next() → the real function never runs.
            context.Result = new FunctionResult(context.Function,
                "BLOCKED by security policy. This action requires human approval. Tell the user you cannot do it.");
            return;
        }
        await next(context);
    }
}
