using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AgentQuest.Agents;
using AgentQuest.Game;
using Microsoft.AspNetCore.Mvc;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.OpenAI;

namespace AgentQuest.Controllers;

public record RateRequest(string QuestionId, string Rating);           // again | hard | good | easy
public record EvaluateRequest(string QuestionId, string Answer);

/// <summary>
/// Interview prep: question bank, spaced-repetition flashcards, and an AI mock interviewer.
/// </summary>
[ApiController]
[Route("api/interview")]
public class InterviewController(ProgressStore store, KernelFactory kernels, IWebHostEnvironment env) : ControllerBase
{
    private static readonly int[] BoxDays = [0, 1, 3, 7, 14, 30, 60];

    private JsonNode Bank() =>
        JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(env.ContentRootPath, "Campaign", "interview.json")))!;

    private JsonNode? Find(string id) =>
        Bank()["questions"]!.AsArray().FirstOrDefault(q => q!["id"]!.GetValue<string>() == id);

    [HttpGet]
    public IActionResult All() => Content(Bank().ToJsonString(), "application/json");

    [HttpGet("progress")]
    public IActionResult Progress()
    {
        var p = store.Snapshot();
        var total = Bank()["questions"]!.AsArray().Count;
        var now = DateTime.Now;
        var unseen = total - p.Cards.Count;
        return Ok(new
        {
            p.Cards,
            total,
            mastered = p.Cards.Values.Count(c => c.Box >= 5),
            due = p.Cards.Values.Count(c => c.Due <= now) + unseen,
            mockAverage = p.MockHistory.Count == 0 ? 0 : Math.Round(p.MockHistory.TakeLast(20).Average(m => m.Score), 1),
            mockCount = p.MockHistory.Count
        });
    }

    /// <summary>Spaced repetition (Leitner): answer well → see it later; struggle → see it again soon.</summary>
    [HttpPost("rate")]
    public IActionResult Rate([FromBody] RateRequest req)
    {
        if (Find(req.QuestionId) is null) return NotFound();
        store.Update(p =>
        {
            var c = p.Cards.TryGetValue(req.QuestionId, out var x) ? x : (p.Cards[req.QuestionId] = new CardState());
            c.Reviews++;
            c.Box = req.Rating switch
            {
                "again" => 1,
                "hard" => Math.Max(1, c.Box),
                "good" => Math.Min(6, c.Box + 1),
                "easy" => Math.Min(6, c.Box + 2),
                _ => c.Box
            };
            c.Due = req.Rating == "again" ? DateTime.Now.AddMinutes(5) : DateTime.Now.AddDays(BoxDays[c.Box]);
        });
        return Ok(store.Snapshot().Cards[req.QuestionId]);
    }

    /// <summary>AI interviewer grades your typed answer against the model answer.</summary>
    [HttpPost("evaluate")]
    public async Task<IActionResult> Evaluate([FromBody] EvaluateRequest req)
    {
        var q = Find(req.QuestionId);
        if (q is null) return NotFound();
        if (string.IsNullOrWhiteSpace(req.Answer) || req.Answer.Length > 5000) return BadRequest("Answer must be 1–5000 characters.");

        var kernel = kernels.Create(new AgentTrace());
        var chat = kernel.GetRequiredService<IChatCompletionService>();
        var history = new ChatHistory(
            "You are a senior interviewer for an Agentic AI / .NET engineer role. Grade the candidate strictly but kindly. " +
            "Compare with the reference answer, but accept correct points phrased differently. Reply EXACTLY in this format:\n" +
            "SCORE: <0-10>\nGOOD: <what they got right>\nMISSING: <key points missed or wrong>\n" +
            "BETTER ANSWER: <a crisp 3-5 sentence interview-ready answer>\nFOLLOW-UP: <one follow-up question an interviewer would ask next>");
        history.AddUserMessage(
            $"QUESTION: {q["question"]}\nREFERENCE ANSWER: {q["answer"]}\nCANDIDATE ANSWER: {req.Answer}");

        try
        {
            var result = await chat.GetChatMessageContentAsync(history, new OpenAIPromptExecutionSettings { Temperature = 0.1 }, kernel);
            var text = result.Content ?? "";
            var m = Regex.Match(text, @"SCORE:\s*(\d+)", RegexOptions.IgnoreCase);
            var score = m.Success ? Math.Clamp(int.Parse(m.Groups[1].Value), 0, 10) : 0;

            store.Update(p =>
            {
                p.MockHistory.Add(new MockResult(DateTime.Now, req.QuestionId, score));
                var c = p.Cards.TryGetValue(req.QuestionId, out var x) ? x : (p.Cards[req.QuestionId] = new CardState());
                c.LastMockScore = score;
            });
            return Ok(new { score, feedback = text });
        }
        catch (HttpRequestException)
        {
            return StatusCode(503, "Can't reach the LLM. Start Ollama or set your OpenAI key. (Flashcards still work offline.)");
        }
    }
}
