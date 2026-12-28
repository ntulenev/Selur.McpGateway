using System.Text.Json;

using Selur.McpGateway.Models.Access;
using Selur.McpGateway.Persistence;

namespace Selur.McpGateway.Gateway.Unit.Tests;

internal sealed class DirectoryRows
{
    internal void Workspace(ScriptedTransaction tx, long revision = 7, bool granted = true)
    {
        tx.Rows("registration FROM agents",
            new { key = "agent/bot", id = new string('3', 32) },
            new { key = "tool/jira__move", id = new string('4', 32) });
        tx.Rows("controls FROM tools", new { key = "jira__move", id = new string('5', 32) });
        tx.Rows("FROM target_revisions", new { key = Case.Revoke.Key, revision });
        Snapshot(tx, revision, granted);
    }

    internal void Snapshot(ScriptedTransaction tx, long revision = 7, bool granted = true, bool imported = false)
    {
        var binding = new RestBinding("move", "/items/{id}", "id", ["status"], "{}", 24);
        tx.Rows("FROM agents", new { id = "bot" });
        tx.Revision(revision);
        tx.Rows("FROM services", new
        {
            id = "jira",
            endpoint = Case.Service.Endpoint.Address.AbsoluteUri,
            disabled = 0L,
            discovered = -50L,
            binding_id = imported ? "binding" : null,
            binding = imported ? JsonSerializer.Serialize(binding) : null
        });
        tx.Rows("FROM tools", new
        {
            source = "jira",
            name = "move",
            description = "Move issue",
            schema = Case.Tool.Schema,
            parameters = """["status"]""",
            required = """["status"]""",
            projection = "[]",
            review = 0L
        });
        tx.Rows("FROM assignments", new
        {
            agent = "bot",
            role = "reader",
            project = "global",
            version = Case.Member.Version!.Value,
            expires = DBNull.Value
        });
        if (granted)
        {
            tx.Rows("FROM grants", new
            {
                role = "reader",
                source = "jira",
                tool = "move",
                version = Case.Grant.Version!.Value,
                expires = 3600000L,
                origin = "source__move",
                rules = """[{"Name":"status","Values":["Open"]}]"""
            });
        }
        else
            tx.Rows("FROM grants");
        tx.Rows("suspended=1");
        tx.Rows("a.budget", new { id = "bot", limit = 20, used = 3 });
        tx.Rows("s.capacity", new { id = "jira", limit = 5, used = 1 });
    }

    internal PolicyScenario Case { get; } = new();
}
