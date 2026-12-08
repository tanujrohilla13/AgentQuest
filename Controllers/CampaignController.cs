using System.Text.Json;
using System.Text.Json.Nodes;
using AgentQuest.Game;
using Microsoft.AspNetCore.Mvc;

namespace AgentQuest.Controllers;

public record CheckRequest(string ItemId, bool Checked);
public record NotesRequest(string Notes);

/// <summary>The 6-month FinSight AI campaign: curriculum, saved progress, and "what's my next task?".</summary>
[ApiController]
[Route("api/campaign")]
public class CampaignController(ProgressStore store, IWebHostEnvironment env) : ControllerBase
{
    private JsonNode LoadCurriculum() =>
        JsonNode.Parse(System.IO.File.ReadAllText(Path.Combine(env.ContentRootPath, "Campaign", "curriculum.json")))!;

    [HttpGet]
    public IActionResult Curriculum() => Content(LoadCurriculum().ToJsonString(), "application/json");

    [HttpGet("progress")]
    public IActionResult Progress()
    {
        var p = store.Snapshot();
        return Ok(new { p.Modules, p.LevelsCleared, streak = Streak(p.StudyDays) });
    }

    [HttpPost("modules/{moduleId}/check")]
    public IActionResult Check(string moduleId, [FromBody] CheckRequest req)
    {
        var module = FindModule(moduleId);
        if (module is null) return NotFound();
        var total = module["build"]!.AsArray().Count + module["done"]!.AsArray().Count;

        store.Update(p =>
        {
            var m = p.Modules.TryGetValue(moduleId, out var x) ? x : (p.Modules[moduleId] = new ModuleProgress());
            m.StartedAt ??= DateTime.Now;
            m.Checked.Remove(req.ItemId);
            if (req.Checked) m.Checked.Add(req.ItemId);
            m.CompletedAt = m.Checked.Count >= total ? (m.CompletedAt ?? DateTime.Now) : null;
        });
        return Ok(store.Snapshot().Modules[moduleId]);
    }

    [HttpPut("modules/{moduleId}/notes")]
    public IActionResult Notes(string moduleId, [FromBody] NotesRequest req)
    {
        if (FindModule(moduleId) is null) return NotFound();
        if (req.Notes.Length > 20000) return BadRequest("Notes too long.");
        store.Update(p =>
        {
            var m = p.Modules.TryGetValue(moduleId, out var x) ? x : (p.Modules[moduleId] = new ModuleProgress());
            m.Notes = req.Notes;
        });
        return NoContent();
    }

    /// <summary>The first unchecked task in the first unfinished module.</summary>
    [HttpGet("next")]
    public IActionResult Next()
    {
        var p = store.Snapshot();
        foreach (var month in LoadCurriculum()["months"]!.AsArray())
        foreach (var mod in month!["modules"]!.AsArray())
        {
            var id = mod!["id"]!.GetValue<string>();
            var done = p.Modules.TryGetValue(id, out var mp) ? mp.Checked : new List<string>();
            var build = mod["build"]!.AsArray();
            for (var i = 0; i < build.Count; i++)
                if (!done.Contains($"b{i}"))
                    return Ok(new { moduleId = id, module = mod["title"]!.GetValue<string>(), task = build[i]!.GetValue<string>() });
            var criteria = mod["done"]!.AsArray();
            for (var i = 0; i < criteria.Count; i++)
                if (!done.Contains($"d{i}"))
                    return Ok(new { moduleId = id, module = mod["title"]!.GetValue<string>(), task = "Verify: " + criteria[i]!.GetValue<string>() });
        }
        return Ok(new { moduleId = (string?)null, module = "All done", task = "You finished the campaign. Build your next app with your AI App Starter!" });
    }

    private JsonNode? FindModule(string id) =>
        LoadCurriculum()["months"]!.AsArray()
            .SelectMany(m => m!["modules"]!.AsArray())
            .FirstOrDefault(m => m!["id"]!.GetValue<string>() == id);

    private static int Streak(List<DateOnly> days)
    {
        var set = days.ToHashSet();
        var d = DateOnly.FromDateTime(DateTime.Now);
        if (!set.Contains(d)) d = d.AddDays(-1);
        var streak = 0;
        while (set.Contains(d)) { streak++; d = d.AddDays(-1); }
        return streak;
    }
}
