namespace Selur.McpGateway.Gateway.Integration.Tests;

public sealed class RecoveryTests
{
    [Fact]
    public async Task RestoresKeysAndPolicyToTwoIndependentHostsAsync()
    {
        var backup = Directory.CreateTempSubdirectory("selur-backup-");
        try
        {
            await using var jira = new SyntheticService("jira");
            await jira.StartAsync();
            await using var original = new GatewayHost();
            await original.StartAsync();
            var token = await original.RegisterAsync(jira);
            await using (var client = await GatewayTests.ClientAsync(original.Endpoint, token))
            {
                Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(client, "jira"));
            }
            await original.BackupAsync(backup);

            for (var attempt = 0; attempt < 2; attempt++)
            {
                await using var restored = new GatewayHost();
                restored.Restore(backup);
                await restored.StartAsync();
                Assert.Single(restored.Audit.History());
                Assert.Single(restored.Admin.Read().Grants);
                await using var client = await GatewayTests.ClientAsync(restored.Endpoint, token);
                Assert.Equal("jira CORE Open", await GatewayTests.ReadAsync(client, "jira"));
                restored.Accounts.Remove(new("reports"));
            }
        }
        finally
        {
            backup.Delete(true);
        }
    }
}
