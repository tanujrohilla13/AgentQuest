using Microsoft.SemanticKernel;

namespace AgentQuest.Agents;

/// <summary>One step the agent took: a tool call, a guardrail decision, a handoff, etc.</summary>
public record TraceStep(string Kind, string Actor, string Detail);

/// <summary>Observability: the list of everything the agent did during one turn.</summary>
public class AgentTrace
{
    public List<TraceStep> Steps { get; } = [];
    public void Add(string kind, string actor, string detail) => Steps.Add(new(kind, actor, detail));
    public IEnumerable<string> ToolNames => Steps.Where(s => s.Kind == "tool").Select(s => s.Detail.Split('(')[0]);
}

/// <summary>
/// A Semantic Kernel filter runs around every function (tool) call.
/// Filters are where production systems add logging, approval checks, rate limits, etc.
/// </summary>
public class TraceFilter(AgentTrace trace) : IFunctionInvocationFilter
{
    public async Task OnFunctionInvocationAsync(FunctionInvocationContext context, Func<FunctionInvocationContext, Task> next)
    {
        var args = string.Join(", ", context.Arguments.Select(a => $"{a.Key}={a.Value}"));
        var name = $"{context.Function.PluginName}.{context.Function.Name}";

        await next(context); // actually run the tool

        var result = context.Result.GetValue<object>()?.ToString() ?? "";
        if (result.Length > 120) result = result[..120] + "…";
        trace.Add("tool", "Agent", $"{name}({args}) → {result}");
    }
}
