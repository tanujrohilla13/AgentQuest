using AgentQuest.Agents;
using AgentQuest.Game;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Agent infrastructure
builder.Services.AddSingleton<KernelFactory>();      // builds a fresh Kernel per request
builder.Services.AddSingleton<MemoryStore>();        // Level 2: conversation memory
builder.Services.AddSingleton<ProgressStore>();      // which levels the player has cleared
builder.Services.AddScoped<LevelRunner>();           // runs the agent for each level

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.UseDefaultFiles();   // serves wwwroot/index.html (the game UI)
app.UseStaticFiles();
app.MapControllers();

app.Run();
