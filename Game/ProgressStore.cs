using System.Text.Json;

namespace AgentQuest.Game;

public class ModuleProgress
{
    public List<string> Checked { get; set; } = [];   // ids like "b0", "d2" (build task 0, done-criteria 2)
    public string Notes { get; set; } = "";
    public DateTime? CompletedAt { get; set; }
    public DateTime? StartedAt { get; set; }
}

public class CardState
{
    public int Box { get; set; } = 1;              // Leitner box 1..6 (6 = mastered)
    public DateTime Due { get; set; } = DateTime.Now;
    public int Reviews { get; set; }
    public int? LastMockScore { get; set; }
}

public record MockResult(DateTime Date, string QuestionId, int Score);

public class LearnerProgress
{
    public Dictionary<string, CardState> Cards { get; set; } = [];
    public List<MockResult> MockHistory { get; set; } = [];
    public List<int> LevelsCleared { get; set; } = [];
    public Dictionary<string, ModuleProgress> Modules { get; set; } = [];
    public List<DateOnly> StudyDays { get; set; } = [];   // for the streak counter
}

/// <summary>
/// Saves your progress to App_Data/progress.json so it survives restarts.
/// Single-learner app, so one file. (Challenge in Month 1.2: move this to SQL Server with EF Core.)
/// </summary>
public class ProgressStore
{
    private readonly string _path;
    private readonly object _lock = new();
    private LearnerProgress _data;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public ProgressStore(IWebHostEnvironment env)
    {
        var dir = Path.Combine(env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "progress.json");
        _data = File.Exists(_path)
            ? JsonSerializer.Deserialize<LearnerProgress>(File.ReadAllText(_path)) ?? new()
            : new();
    }

    public LearnerProgress Snapshot()
    {
        lock (_lock) return JsonSerializer.Deserialize<LearnerProgress>(JsonSerializer.Serialize(_data))!;
    }

    public void Update(Action<LearnerProgress> change)
    {
        lock (_lock)
        {
            change(_data);
            var today = DateOnly.FromDateTime(DateTime.Now);
            if (!_data.StudyDays.Contains(today)) _data.StudyDays.Add(today);
            File.WriteAllText(_path, JsonSerializer.Serialize(_data, Json));
        }
    }

    // Used by the 7 game levels
    public void MarkCleared(string _, int levelId) =>
        Update(p => { if (!p.LevelsCleared.Contains(levelId)) p.LevelsCleared.Add(levelId); });

    public int[] Get(string _) => Snapshot().LevelsCleared.OrderBy(x => x).ToArray();
}
