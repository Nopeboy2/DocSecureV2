using System.Data.Common;
using DocSecureV2.Application.Interfaces;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace DocSecureV2.Infrastructure.Interceptors;

public class RlsInterceptor(ICurrentUserService currentUserService) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = CreateSessionCommand(connection);
        command.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        await using var command = CreateSessionCommand(connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private DbCommand CreateSessionCommand(DbConnection connection)
    {
        var command = connection.CreateCommand();
        command.CommandText = """
            SELECT set_config('app.current_user_id', @user_id, false),
                   set_config('app.current_user_dept', @department_id, false),
                   set_config('app.current_user_role', @role, false);
            """;
        AddParameter(command, "user_id", currentUserService.UserId);
        AddParameter(command, "department_id", currentUserService.DepartmentId);
        AddParameter(command, "role", currentUserService.Role);
        return command;
    }

    private static void AddParameter(DbCommand command, string name, string? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? "";
        command.Parameters.Add(parameter);
    }
}
