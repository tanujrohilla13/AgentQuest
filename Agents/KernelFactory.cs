using Microsoft.SemanticKernel;

namespace AgentQuest.Agents;

/// <summary>
/// Builds a Semantic Kernel instance. A Kernel = LLM connection + plugins (tools) + filters.
/// We build one per request so each level gets only the tools it is allowed to use
/// (principle of least privilege — an important agent-security idea).
/// </summary>
public class KernelFactory(IConfiguration config)
{
    public Kernel Create(AgentTrace trace, params object[] plugins)
    {
        var llm = config.GetSection("Llm");
        var provider = llm["Provider"] ?? "Ollama";
        var model = llm["Model"] ?? "llama3.1";
        var apiKey = llm["ApiKey"];

        var builder = Kernel.CreateBuilder();

        if (provider.Equals("OpenAI", StringComparison.OrdinalIgnoreCase))
        {
            builder.AddOpenAIChatCompletion(model, apiKey!);
        }
        else
        {
            // Ollama exposes an OpenAI-compatible API, so the same connector works.
            var endpoint = new Uri(llm["Endpoint"] ?? "http://localhost:11434/v1");
            builder.AddOpenAIChatCompletion(model, endpoint, string.IsNullOrEmpty(apiKey) ? "ollama" : apiKey);
        }

        var kernel = builder.Build();

        foreach (var plugin in plugins)
            kernel.Plugins.AddFromObject(plugin, plugin.GetType().Name.Replace("Plugin", ""));

        // Every tool call the agent makes is recorded, so the game can show the agent's "actions".
        kernel.FunctionInvocationFilters.Add(new TraceFilter(trace));
        return kernel;
    }
}
