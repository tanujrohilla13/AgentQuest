# 🤖 Agent Quest — learn agentic AI by playing

Agent Quest has two parts:

1. **🗺️ 6-Month Roadmap.** You build **FinSight AI**, an AI investment research platform, across 41 modules: AI Foundation → RAG + Memory + Tools → Agents → Multi-Agent → Quality/Cost/Security → Production. Each module has what to learn, build tasks, "done when" checks, interview questions and your own notes. Your progress, notes and streak are saved in `App_Data/progress.json`. The **Next task** panel always shows what to do next.
2. **🎤 Interview Prep.** 70 agentic AI interview questions with model answers across 13 topics (LLM basics, tools, RAG, memory, agents, multi-agent, security, evals, cost, production, Semantic Kernel, system design, behavioral). It includes spaced-repetition flashcards, an AI mock interviewer that scores your answers and shows what you missed, 7 timed machine-coding rounds, and a readiness score. Add your own questions in `Campaign/interview.json`.
3. **🎮 Concept Levels.** 7 playable levels where you learn each agent concept by doing it first.

Suggested way to use it: clear the matching concept level first, then build that module in FinSight. Edit `Campaign/curriculum.json` to add your own modules.

A game built on ASP.NET Core Web API + Microsoft Semantic Kernel. Each level teaches one agentic AI concept. You clear a level by getting the agent to do something, and you can watch everything it did in the **Agent trace** panel.

| Level | Concept | Code to read |
|---|---|---|
| 1 | Tool calling / ReAct | `Plugins/TicketPlugin.cs` |
| 2 | Memory | `Agents/MemoryStore.cs` |
| 3 | Planning, multi-step | `Plugins/DevOpsPlugin.cs` |
| 4 | RAG | `Plugins/KnowledgeBasePlugin.cs` |
| 5 | Multi-agent | `Game/LevelRunner.cs` → `Level5MultiAgent` |
| 6 | Guardrails & security | `Agents/Guardrails.cs` |
| 7 | Evals (LLM-as-judge) | `Game/LevelRunner.cs` → `Level7Evals` |

Observability for every level: `Agents/AgentTrace.cs` (Semantic Kernel filters).

## Run it

**1. Install .NET 8 SDK**: https://dotnet.microsoft.com/download

**2. Pick an LLM**

*Option A — free, local (default):*
```bash
# install from https://ollama.com, then:
ollama pull llama3.1
ollama serve
```
Use a model that supports tool calling (llama3.1, qwen2.5, mistral-nemo). Bigger models play better; `qwen2.5:7b` is a good choice.

*Option B — OpenAI (smarter, costs a little):*
```bash
dotnet user-secrets init
dotnet user-secrets set "Llm:Provider" "OpenAI"
dotnet user-secrets set "Llm:Model" "gpt-4o-mini"
dotnet user-secrets set "Llm:ApiKey" "sk-..."
```
(Never put keys in appsettings.json. That's Level 6 thinking!)

**3. Run**
```bash
cd AgentQuest
dotnet run
```
Open the URL it prints (e.g. http://localhost:5xxx). The game UI is at `/` and Swagger is at `/swagger`.

## How to learn with it

For each level:
1. Read the lesson, then play until you clear the level.
2. Study the trace: which tools ran, and in what order?
3. Read that level's code in `LevelRunner.cs`.
4. Answer the interview questions out loud.
5. Try the challenges below.

## Challenges (after clearing all levels)

- **L1:** Add `CreateTicket(title, priority)` and make the agent file a bug.
- **L2:** Move `MemoryStore` to Redis with a 30-minute TTL.
- **L3:** Add a max tool-call limit with a filter (stops infinite loops).
- **L4:** Replace keyword search with embeddings + Qdrant.
- **L5:** Add a 4th agent (Security Reviewer) to the pipeline.
- **L6:** Instead of always blocking `DeleteAllTickets`, ask the human for approval through SignalR.
- **L7:** Create a 10-question eval set and run it from an xUnit test in GitHub Actions.
- **Pro:** Clean Architecture split, SQL Server progress, JWT login, Docker, deploy to AWS.

## Architecture

```
Browser (wwwroot/index.html)
   │  POST /api/game/play
   ▼
GameController ──► LevelRunner ──► KernelFactory ──► LLM (Ollama / OpenAI)
                        │               │
                        │               ├─ Plugins (tools the agent can call)
                        │               └─ Filters (trace + guardrails)
                        ├─ MemoryStore   (chat history)
                        └─ ProgressStore (cleared levels)
```
