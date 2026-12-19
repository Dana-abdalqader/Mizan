using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Mizan.Api.IntegrationTests;

/// <summary>
/// Starts a real PostgreSQL in Docker for each test and points the API at it.
/// </summary>
public sealed class HealthEndpointTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17").Build();
    private WebApplicationFactory<Program> _api = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        // Split the container's connection string the same way the API expects it:
        // everything except the password, and the password on its own.
        var connection = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString());
        var password = connection.Password!;
        connection.Password = null;

        _api = new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
        {
            // Not "Development": that would load appsettings.Development.json and your
            // user-secrets, and the test could pass against your local Docker database.
            host.UseEnvironment("Testing");
            host.UseSetting("ConnectionStrings:Postgres", connection.ConnectionString);
            host.UseSetting("Postgres:Password", password);
        });
    }

    public async Task DisposeAsync()
    {
        await _api.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task Health_is_healthy_when_postgres_is_up()
    {
        var response = await _api.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Health_is_unhealthy_when_postgres_is_down()
    {
        var client = _api.CreateClient();
        await _postgres.StopAsync();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync());
    }
}
