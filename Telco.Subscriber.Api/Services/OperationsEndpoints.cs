using Dapper;
using Npgsql;
using Telco.Subscriber.Api.Security;
using Telco.Subscriber.Core.Entities;

namespace Telco.Subscriber.Api.Services;

public static class OperationsEndpoints
{
    public static void MapOperations(this WebApplication app)
    {
        app.MapGet("/health/live", () => Results.Ok(new { status = "alive" })).AllowAnonymous();

        var group = app.MapGroup("/api/operations");
        group.MapGet("/edrs/{edrId:guid}", GetEdrAsync).RequireAuthorization(SecurityExtensions.Read);
        group.MapPost("/assist", AssistAsync).RequireAuthorization(SecurityExtensions.Assist);
    }

    private static async Task<IResult> GetEdrAsync(Guid edrId, IConfiguration config, CancellationToken ct)
    {
        await using var db = new NpgsqlConnection(config.GetConnectionString("TelcoCoreDb"));
        var logs = await db.QueryAsync<EdrAuditLog>(new CommandDefinition("""
            SELECT id, edr_id AS EdrId, created_at AS CreatedAt, downstream_system AS DownstreamSystem,
                   action, status
            FROM edr_audit_logs WHERE edr_id = @EdrId ORDER BY created_at DESC LIMIT 100
            """, new { EdrId = edrId }, cancellationToken: ct));
        // Do not expose raw exceptions, customer identifiers, or payloads through this endpoint.
        var results = logs.Select(log => new { log.Id, log.EdrId, log.CreatedAt, log.DownstreamSystem, log.Action, log.Status }).ToArray();
        return results.Length == 0 ? Results.NotFound() : Results.Ok(results);
    }

    private static async Task<IResult> AssistAsync(AssistRequest request, RunbookAssistant assistant, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Question) || request.Question.Length > 500)
            return Results.BadRequest(new { error = "Provide a question of 1–500 characters. Do not include personal data." });

        try
        {
            return Results.Ok(await assistant.AskAsync(request.Question, ct));
        }
        catch (HttpRequestException)
        {
            return Results.Problem("The configured AI provider is unavailable.", statusCode: 502);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Results.Problem("The configured AI provider timed out.", statusCode: 504);
        }
        catch (System.Text.Json.JsonException)
        {
            return Results.Problem("The configured AI provider returned an invalid response.", statusCode: 502);
        }
    }
}

public sealed record AssistRequest(string Question);
