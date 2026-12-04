using System.Data;
using System.Data.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using TeamFlow.Application.Common.Interfaces;

namespace TeamFlow.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Sets PostgreSQL session configuration parameters for Row-Level Security (RLS)
/// whenever an EF Core database connection is opened, and clears them before the
/// connection returns to the pool to prevent cross-tenant leakage.
/// </summary>
public sealed class TenantRlsConnectionInterceptor : DbConnectionInterceptor
{
    private static readonly string[] AuthBypassPaths =
    [
        "/api/auth/login",
        "/api/auth/register",
        "/api/auth/refresh-token"
    ];

    private const string SetSessionSql = """
        SELECT
            set_config('app.current_tenant_id', @tenantId, false),
            set_config('app.current_user_id', @userId, false),
            set_config('app.bypass_rls', @bypassRls, false);
        """;

    private const string ResetSessionSql = """
        SELECT
            set_config('app.current_tenant_id', '', false),
            set_config('app.current_user_id', '', false),
            set_config('app.bypass_rls', 'off', false);
        """;

    private readonly ICurrentUserService _currentUserService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public TenantRlsConnectionInterceptor(
        ICurrentUserService currentUserService,
        IHttpContextAccessor httpContextAccessor)
    {
        _currentUserService = currentUserService;
        _httpContextAccessor = httpContextAccessor;
    }

    public (string TenantId, string UserId, string BypassRls) ResolveSessionContext()
    {
        var httpContext = _httpContextAccessor.HttpContext;
        var path = httpContext?.Request.Path.Value;

        var isAuthFlow = path is not null && AuthBypassPaths.Any(p =>
            path.StartsWith(p, StringComparison.OrdinalIgnoreCase));

        // Only allow bypass_rls for background/system workers (no HttpContext) or
        // anonymous auth endpoints (login/register/refresh). Any other unauthenticated
        // HTTP request fails closed with bypass_rls = 'off' and empty tenant/user IDs.
        var bypass = httpContext is null || isAuthFlow;

        var tenantId = _currentUserService.OrganizationId?.ToString() ?? string.Empty;
        var userId = _currentUserService.UserId?.ToString() ?? string.Empty;

        return (tenantId, userId, bypass ? "on" : "off");
    }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        if (connection is not NpgsqlConnection)
        {
            return;
        }

        using var command = CreateSetCommand(connection);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(
        DbConnection connection,
        ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (connection is not NpgsqlConnection)
        {
            return;
        }

        await using var command = CreateSetCommand(connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public override InterceptionResult ConnectionClosing(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        if (connection is NpgsqlConnection && connection.State == ConnectionState.Open)
        {
            try
            {
                using var command = connection.CreateCommand();
                command.CommandText = ResetSessionSql;
                command.ExecuteNonQuery();
            }
            catch
            {
                // Ignore cleanup errors on faulted/aborted connections so original exceptions aren't masked
            }
        }

        return base.ConnectionClosing(connection, eventData, result);
    }

    public override async ValueTask<InterceptionResult> ConnectionClosingAsync(
        DbConnection connection,
        ConnectionEventData eventData,
        InterceptionResult result)
    {
        if (connection is NpgsqlConnection && connection.State == ConnectionState.Open)
        {
            try
            {
                await using var command = connection.CreateCommand();
                command.CommandText = ResetSessionSql;
                await command.ExecuteNonQueryAsync();
            }
            catch
            {
                // Ignore cleanup errors on faulted/aborted connections so original exceptions aren't masked
            }
        }

        return await base.ConnectionClosingAsync(connection, eventData, result);
    }

    private DbCommand CreateSetCommand(DbConnection connection)
    {
        var (tenantId, userId, bypassRls) = ResolveSessionContext();

        var command = connection.CreateCommand();
        command.CommandText = SetSessionSql;

        AddParameter(command, "@tenantId", tenantId);
        AddParameter(command, "@userId", userId);
        AddParameter(command, "@bypassRls", bypassRls);

        return command;
    }

    private static void AddParameter(DbCommand command, string name, string value)
    {
        var param = command.CreateParameter();
        param.ParameterName = name;
        param.Value = value;
        command.Parameters.Add(param);
    }
}
