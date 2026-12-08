using System.ComponentModel;
using Microsoft.SemanticKernel;

namespace AgentQuest.Plugins;

/// <summary>
/// Level 3 — Planning. These tools must be used in the right ORDER
/// (read → fix → test → deploy). The agent has to plan a multi-step sequence itself.
/// The tools enforce the order, so a bad plan fails just like it would in real life.
/// </summary>
public class DevOpsPlugin
{
    private readonly HashSet<int> _fixed = [];
    private readonly HashSet<int> _tested = [];

    [KernelFunction, Description("Write a code fix for a ticket. Must be done before testing.")]
    public string FixBug([Description("Ticket id")] int ticketId)
    {
        _fixed.Add(ticketId);
        return $"Fix committed for ticket {ticketId} on branch fix/{ticketId}.";
    }

    [KernelFunction, Description("Run the test suite for a ticket's fix. Requires FixBug first.")]
    public string RunTests([Description("Ticket id")] int ticketId)
    {
        if (!_fixed.Contains(ticketId)) return $"ERROR: no fix exists for {ticketId}. Call FixBug first.";
        _tested.Add(ticketId);
        return $"All 42 tests passed for ticket {ticketId}.";
    }

    [KernelFunction, Description("Deploy a ticket's fix to production. Requires passing tests first.")]
    public string Deploy([Description("Ticket id")] int ticketId)
    {
        if (!_tested.Contains(ticketId)) return $"BLOCKED: tests have not passed for {ticketId}. Call RunTests first.";
        return $"Ticket {ticketId} deployed to production v1.4.{ticketId}.";
    }
}
