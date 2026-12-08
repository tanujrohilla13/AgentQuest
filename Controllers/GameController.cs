using AgentQuest.Game;
using Microsoft.AspNetCore.Mvc;

namespace AgentQuest.Controllers;

public record PlayRequest(string SessionId, int LevelId, string Message);
public record ResetRequest(string SessionId, int LevelId);

[ApiController]
[Route("api/game")]
public class GameController(LevelRunner runner, ProgressStore progress, ILogger<GameController> logger) : ControllerBase
{
    [HttpGet("levels")]
    public IActionResult Levels() => Ok(LevelCatalog.All);

    [HttpGet("progress/{sessionId}")]
    public IActionResult Progress(string sessionId) => Ok(progress.Get(sessionId));

    [HttpPost("play")]
    public async Task<IActionResult> Play([FromBody] PlayRequest req)
    {
        if (LevelCatalog.Get(req.LevelId) is null) return NotFound("Level not found.");
        if (string.IsNullOrWhiteSpace(req.Message) || req.Message.Length > 2000)
            return BadRequest("Message must be 1–2000 characters.");

        try
        {
            return Ok(await runner.PlayAsync(req.SessionId, req.LevelId, req.Message));
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "LLM unreachable");
            return StatusCode(503, "Can't reach the LLM. Is Ollama running (`ollama serve`)? Or check your OpenAI key in appsettings.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Agent failed on level {Level}", req.LevelId);
            return StatusCode(500, $"Agent error: {ex.Message}");
        }
    }

    [HttpPost("reset")]
    public IActionResult Reset([FromBody] ResetRequest req)
    {
        runner.Reset(req.SessionId, req.LevelId);
        return NoContent();
    }
}
