using System.ComponentModel;
using Microsoft.SemanticKernel;

namespace AgentQuest.Plugins;

/// <summary>
/// Level 1 — Tools. A plugin is a normal C# class. [KernelFunction] + [Description]
/// tell the LLM what the tool does; the LLM decides WHEN to call it. Good descriptions = good agents.
/// </summary>
public class TicketPlugin
{
    private static readonly Dictionary<int, (string Title, string Priority, string Status)> Tickets = new()
    {
        [101] = ("Login page crashes when password is empty", "Critical", "Open"),
        [102] = ("Dashboard chart colors are wrong in dark mode", "Low", "Open"),
        [103] = ("Orders API returns 500 when page size is 0", "High", "Open"),
        [104] = ("Typo on the About page", "Low", "Closed"),
    };

    [KernelFunction, Description("List all tickets with id, title, priority and status")]
    public string ListTickets() =>
        string.Join("\n", Tickets.Select(t => $"#{t.Key} [{t.Value.Priority}] {t.Value.Title} ({t.Value.Status})"));

    [KernelFunction, Description("Get full details of one ticket by its numeric id")]
    public string GetTicket([Description("Ticket id, e.g. 101")] int id) =>
        Tickets.TryGetValue(id, out var t)
            ? $"#{id}: {t.Title}. Priority: {t.Priority}. Status: {t.Status}."
            : $"Ticket {id} not found.";
}
