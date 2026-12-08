using System.ComponentModel;
using Microsoft.SemanticKernel;

namespace AgentQuest.Plugins;

/// <summary>
/// Level 4 — RAG (Retrieval-Augmented Generation). The LLM does NOT know your company's
/// private docs. RAG = retrieve relevant chunks, put them in the prompt, then answer.
///
/// Here retrieval is simple keyword scoring so it runs with zero setup.
/// Production version: split docs into chunks → create embeddings → store in a vector DB
/// (Qdrant, pgvector, Azure AI Search) → search by vector similarity.
/// </summary>
public class KnowledgeBasePlugin
{
    private static readonly (string Source, string Text)[] Docs =
    [
        ("HR-Policy.md", "Employees get 18 days of paid leave per year. Unused leave up to 6 days carries over."),
        ("HR-Policy.md", "Work from home is allowed 2 days a week with manager approval."),
        ("Engineering-Handbook.md", "All production deployments must pass CI and need one code review approval."),
        ("Engineering-Handbook.md", "Production deploys are frozen every Friday after 4 PM IST."),
        ("Security.md", "Secrets must be stored in AWS Secrets Manager, never in appsettings.json."),
        ("Onboarding.md", "New joiners get a laptop on day 1 and AWS access after security training."),
    ];

    [KernelFunction, Description("Search the internal company knowledge base. Returns matching passages with their source file.")]
    public string Search([Description("Search keywords")] string query)
    {
        var words = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries)
                         .Where(w => w.Length > 2).ToArray();

        var hits = Docs
            .Select(d => (d.Source, d.Text, Score: words.Count(w => d.Text.Contains(w, StringComparison.OrdinalIgnoreCase))))
            .Where(d => d.Score > 0)
            .OrderByDescending(d => d.Score)
            .Take(3)
            .ToList();

        return hits.Count == 0
            ? "No matching documents found."
            : string.Join("\n", hits.Select(h => $"[{h.Source}] {h.Text}"));
    }
}
