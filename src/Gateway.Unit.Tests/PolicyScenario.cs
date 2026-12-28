using System.Collections.Immutable;

using Selur.McpGateway.Models.Access;

namespace Selur.McpGateway.Gateway.Unit.Tests;

internal sealed class PolicyScenario
{
    internal PolicyScenario()
    {
        Service = new(new("jira"), new(new Uri("https://issues.example.test/mcp")))
        {
            Revision = 7
        };
        Tool = new(new(Service.Id, new("move")), "Move issue",
            """{"type":"object","properties":{"status":{"type":"string"}},"required":["status"]}""",
            [new("status")], [new("status")]);
        Member = new(Agent, Role, new("global")) { Version = new(new string('1', 32)) };
        Grant = new(Role, Tool, Rules("Open"))
        {
            Version = new(new string('2', 32)),
            Origin = "source__move"
        };
        State = new([Agent], [Service], [Tool], [Member], [Grant])
        {
            Revision = 7,
            AsOf = DateTimeOffset.UnixEpoch
        };
    }

    internal static ImmutableArray<ParameterRule> Rules(params string[] values) =>
        [new(new("status"), [.. values])];

    internal PolicyWorkspace Workspace(DirectorySnapshot? snapshot = null) =>
        new(snapshot ?? State, ImmutableDictionary<string, RegistrationId>.Empty
            .Add("agent/bot", new(new string('3', 32)))
            .Add("tool/jira__move", new(new string('4', 32))),
            ImmutableDictionary<string, ControlVersion>.Empty
                .Add(Name, new(new string('5', 32))),
            ImmutableDictionary<string, long>.Empty);

    internal PolicySuite Suite(string expected = "Allow") =>
        new("smoke", 2, true, [new(Agent, Tool.Id, Arguments, expected)]);

    internal PolicyEdit Revoke => new(null, Tool.Id, Role, [], null, false);
    internal PolicyEdit Review => new(null, Tool.Id, null, [], null, true);
    internal PolicyEdit Unassign => new(Member, null, null, [], null, false);
    internal AgentId Agent { get; } = new("bot");
    internal RoleId Role { get; } = new("reader");
    internal ToolDefinition Tool { get; }
    internal string Name => Tool.Id.Qualified;
    internal Service Service { get; }
    internal Assignment Member { get; }
    internal Grant Grant { get; }
    internal DirectorySnapshot State { get; }
    internal ImmutableArray<Argument> Arguments { get; } =
        [new(new("status"), "Open", TypeCode.String)];
}
