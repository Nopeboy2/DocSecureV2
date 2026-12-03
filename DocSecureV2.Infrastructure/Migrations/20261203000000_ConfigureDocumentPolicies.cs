using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DocSecureV2.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261203000000_ConfigureDocumentPolicies")]
public class ConfigureDocumentPolicies : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS doc_access_policy ON "Documents";

            CREATE POLICY doc_select_policy ON "Documents" FOR SELECT USING (
                current_setting('app.current_user_role', true) = 'Admin'
                OR "CreatedBy" = NULLIF(current_setting('app.current_user_id', true), '')::uuid
                OR (
                    "Status" = 'Published'
                    AND (
                        "DepartmentId" = NULLIF(current_setting('app.current_user_dept', true), '')::int
                        OR EXISTS (
                            SELECT 1 FROM "DocumentShares" AS share
                            WHERE share."DocumentId" = "Documents"."Id"
                              AND share."DepartmentId" = NULLIF(current_setting('app.current_user_dept', true), '')::int
                        )
                    )
                )
            );

            CREATE POLICY doc_insert_policy ON "Documents" FOR INSERT WITH CHECK (
                "CreatedBy" = NULLIF(current_setting('app.current_user_id', true), '')::uuid
                AND (
                    current_setting('app.current_user_role', true) = 'Admin'
                    OR "DepartmentId" = NULLIF(current_setting('app.current_user_dept', true), '')::int
                )
            );

            CREATE POLICY doc_update_policy ON "Documents" FOR UPDATE USING (
                current_setting('app.current_user_role', true) = 'Admin'
                OR (
                    "CreatedBy" = NULLIF(current_setting('app.current_user_id', true), '')::uuid
                    AND "DepartmentId" = NULLIF(current_setting('app.current_user_dept', true), '')::int
                )
            ) WITH CHECK (
                current_setting('app.current_user_role', true) = 'Admin'
                OR (
                    "CreatedBy" = NULLIF(current_setting('app.current_user_id', true), '')::uuid
                    AND "DepartmentId" = NULLIF(current_setting('app.current_user_dept', true), '')::int
                )
            );

            CREATE POLICY doc_delete_policy ON "Documents" FOR DELETE USING (
                current_setting('app.current_user_role', true) = 'Admin'
            );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP POLICY IF EXISTS doc_delete_policy ON "Documents";
            DROP POLICY IF EXISTS doc_update_policy ON "Documents";
            DROP POLICY IF EXISTS doc_insert_policy ON "Documents";
            DROP POLICY IF EXISTS doc_select_policy ON "Documents";
            CREATE POLICY doc_access_policy ON "Documents" FOR SELECT USING (
                "CreatedBy" = NULLIF(current_setting('app.current_user_id', true), '')::uuid
                OR (
                    "DepartmentId" = NULLIF(current_setting('app.current_user_dept', true), '')::int
                    AND (
                        "Status" = '                  Published'
                        OR ("Status" = 'Pending' AND current_setting('app.current_user_role', true) = 'Manager')
                    )
                )
            );
            """);
    }
}
