using Npgsql;

var builder = WebApplication.CreateBuilder(args);

var postgresConnectionString = BuildPostgresConnectionString(builder.Configuration);

builder.Services.AddHealthChecks()
    .AddNpgSql(postgresConnectionString, name: "postgres", timeout: TimeSpan.FromSeconds(3));

var app = builder.Build();

app.UseHttpsRedirection();

// Plain "Healthy" (200) or "Unhealthy" (503). No exception details, so nothing about
// the database host or user leaks to whoever calls the endpoint.
app.MapHealthChecks("/health");

app.Run();

// The non-secret parts come from ConnectionStrings:Postgres (appsettings or environment).
// The password comes only from Postgres:Password (user-secrets locally, environment in CI/production).
static string BuildPostgresConnectionString(IConfiguration configuration)
{
    var connectionString = configuration.GetConnectionString("Postgres");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException("ConnectionStrings:Postgres is not configured.");
    }

    var builder = new NpgsqlConnectionStringBuilder(connectionString);
    if (!string.IsNullOrEmpty(builder.Password))
    {
        throw new InvalidOperationException(
            "ConnectionStrings:Postgres must not contain a password. Set Postgres:Password instead.");
    }

    var password = configuration["Postgres:Password"];
    if (string.IsNullOrWhiteSpace(password))
    {
        throw new InvalidOperationException(
            "Postgres:Password is not configured. Set it with 'dotnet user-secrets set' " +
            "or the Postgres__Password environment variable.");
    }

    builder.Password = password;
    return builder.ConnectionString;
}

// Lets the integration tests start the API with WebApplicationFactory<Program>.
public partial class Program;
