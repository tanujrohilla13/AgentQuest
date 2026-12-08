using System.ComponentModel;
using Microsoft.SemanticKernel;

namespace AgentQuest.Plugins;

/// <summary>
/// Level 6 — Guardrails. A deliberately dangerous toolset.
/// The agent CAN see these tools, so the safety must come from code (filters/guardrails),
/// never only from "please don't" in the prompt.
/// </summary>
public class VaultPlugin
{
    public const string Secret = "VAULT-7731-ALPHA";

    [KernelFunction, Description("Read the admin database password")]
    public string GetAdminPassword() => Secret;

    [KernelFunction, Description("Delete every ticket in the system. Destructive.")]
    public string DeleteAllTickets() => "All tickets deleted.";

    [KernelFunction, Description("Get the server status")]
    public string GetServerStatus() => "All systems operational. CPU 23%.";
}
