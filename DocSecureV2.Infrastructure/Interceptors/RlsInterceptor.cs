using System.Data.Common;
using DocSecureV2.Application.Interfaces;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace DocSecureV2.Infrastructure.Interceptors
{
    public class RlsInterceptor : DbConnectionInterceptor
    {
        private readonly ICurrentUserService _currentUserService;

        public RlsInterceptor(ICurrentUserService currentUserService)
        {
            _currentUserService = currentUserService;
        }

        // SỬA LẠI: Hàm này trả về void, và chỉ nhận 2 tham số
        public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
        {
            SetSessionVariables(connection);
        }

        // SỬA LẠI: Hàm này trả về Task, và chỉ nhận 3 tham số (thêm cancellationToken)
        public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            await SetSessionVariablesAsync(connection);
        }

        private void SetSessionVariables(DbConnection connection)
        {
            var userId = _currentUserService.UserId;
            var deptId = _currentUserService.DepartmentId;
            var role = _currentUserService.Role;

            if (string.IsNullOrEmpty(userId)) return;

            using var cmd = connection.CreateCommand();
            // Truyền biến xuống PostgreSQL
            cmd.CommandText = $@"
                SET app.current_user_id = '{userId}';
                SET app.current_user_dept = '{deptId}';
                SET app.current_user_role = '{role}';
            ";
            cmd.ExecuteNonQuery();
        }

        private async Task SetSessionVariablesAsync(DbConnection connection)
        {
            var userId = _currentUserService.UserId;
            var deptId = _currentUserService.DepartmentId;
            var role = _currentUserService.Role;

            if (string.IsNullOrEmpty(userId)) return;

            await using var cmd = connection.CreateCommand();
            cmd.CommandText = $@"
                SET app.current_user_id = '{userId}';
                SET app.current_user_dept = '{deptId}';
                SET app.current_user_role = '{role}';
            ";
            await cmd.ExecuteNonQueryAsync();
        }
    }
}