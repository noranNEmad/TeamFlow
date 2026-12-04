using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TeamFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnablePostgreSqlRowLevelSecurity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Core Tenant-Scoped Tables (Fail-Closed: strict OrganizationId isolation, no bypass)
            migrationBuilder.Sql("""
                ALTER TABLE projects ENABLE ROW LEVEL SECURITY;
                ALTER TABLE projects FORCE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS projects_tenant_isolation ON projects;
                CREATE POLICY projects_tenant_isolation ON projects
                    FOR ALL
                    USING ("OrganizationId" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid)
                    WITH CHECK ("OrganizationId" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid);

                ALTER TABLE tasks ENABLE ROW LEVEL SECURITY;
                ALTER TABLE tasks FORCE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS tasks_tenant_isolation ON tasks;
                CREATE POLICY tasks_tenant_isolation ON tasks
                    FOR ALL
                    USING ("OrganizationId" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid)
                    WITH CHECK ("OrganizationId" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid);

                ALTER TABLE comments ENABLE ROW LEVEL SECURITY;
                ALTER TABLE comments FORCE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS comments_tenant_isolation ON comments;
                CREATE POLICY comments_tenant_isolation ON comments
                    FOR ALL
                    USING ("OrganizationId" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid)
                    WITH CHECK ("OrganizationId" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid);

                ALTER TABLE teams ENABLE ROW LEVEL SECURITY;
                ALTER TABLE teams FORCE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS teams_tenant_isolation ON teams;
                CREATE POLICY teams_tenant_isolation ON teams
                    FOR ALL
                    USING ("OrganizationId" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid)
                    WITH CHECK ("OrganizationId" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid);

                ALTER TABLE team_members ENABLE ROW LEVEL SECURITY;
                ALTER TABLE team_members FORCE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS team_members_tenant_isolation ON team_members;
                CREATE POLICY team_members_tenant_isolation ON team_members
                    FOR ALL
                    USING (
                        EXISTS (
                            SELECT 1 FROM teams t
                            WHERE t."Id" = team_members."TeamId"
                              AND t."OrganizationId" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid
                        )
                    )
                    WITH CHECK (
                        EXISTS (
                            SELECT 1 FROM teams t
                            WHERE t."Id" = team_members."TeamId"
                              AND t."OrganizationId" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid
                        )
                    );
                """);

            // 2. Identity & Workspace Tables (Tenant/User isolated for authenticated traffic; auth bypass for login/register/refresh)
            migrationBuilder.Sql("""
                ALTER TABLE organizations ENABLE ROW LEVEL SECURITY;
                ALTER TABLE organizations FORCE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS organizations_tenant_isolation ON organizations;
                CREATE POLICY organizations_tenant_isolation ON organizations
                    FOR ALL
                    USING (
                        current_setting('app.bypass_rls', true) = 'on'
                        OR "Id" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid
                    )
                    WITH CHECK (
                        current_setting('app.bypass_rls', true) = 'on'
                        OR "Id" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid
                    );

                ALTER TABLE organization_members ENABLE ROW LEVEL SECURITY;
                ALTER TABLE organization_members FORCE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS organization_members_tenant_isolation ON organization_members;
                CREATE POLICY organization_members_tenant_isolation ON organization_members
                    FOR ALL
                    USING (
                        current_setting('app.bypass_rls', true) = 'on'
                        OR "OrganizationId" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid
                    )
                    WITH CHECK (
                        current_setting('app.bypass_rls', true) = 'on'
                        OR "OrganizationId" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid
                    );

                ALTER TABLE refresh_tokens ENABLE ROW LEVEL SECURITY;
                ALTER TABLE refresh_tokens FORCE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS refresh_tokens_user_isolation ON refresh_tokens;
                CREATE POLICY refresh_tokens_user_isolation ON refresh_tokens
                    FOR ALL
                    USING (
                        current_setting('app.bypass_rls', true) = 'on'
                        OR "UserId" = NULLIF(current_setting('app.current_user_id', true), '')::uuid
                    )
                    WITH CHECK (
                        current_setting('app.bypass_rls', true) = 'on'
                        OR "UserId" = NULLIF(current_setting('app.current_user_id', true), '')::uuid
                    );

                ALTER TABLE users ENABLE ROW LEVEL SECURITY;
                ALTER TABLE users FORCE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS users_tenant_isolation ON users;
                CREATE POLICY users_tenant_isolation ON users
                    FOR ALL
                    USING (
                        current_setting('app.bypass_rls', true) = 'on'
                        OR "Id" = NULLIF(current_setting('app.current_user_id', true), '')::uuid
                        OR EXISTS (
                            SELECT 1 FROM organization_members om
                            WHERE om."UserId" = users."Id"
                              AND om."OrganizationId" = NULLIF(current_setting('app.current_tenant_id', true), '')::uuid
                        )
                    )
                    WITH CHECK (
                        current_setting('app.bypass_rls', true) = 'on'
                        OR "Id" = NULLIF(current_setting('app.current_user_id', true), '')::uuid
                    );
                """);

            // 3. System Outbox Table (Authenticated tenants can only INSERT domain events; only background worker can SELECT/UPDATE/DELETE)
            migrationBuilder.Sql("""
                ALTER TABLE "OutboxMessages" ENABLE ROW LEVEL SECURITY;
                ALTER TABLE "OutboxMessages" FORCE ROW LEVEL SECURITY;
                DROP POLICY IF EXISTS outbox_messages_insert_policy ON "OutboxMessages";
                DROP POLICY IF EXISTS outbox_messages_system_select_policy ON "OutboxMessages";
                DROP POLICY IF EXISTS outbox_messages_system_update_policy ON "OutboxMessages";
                DROP POLICY IF EXISTS outbox_messages_system_delete_policy ON "OutboxMessages";

                CREATE POLICY outbox_messages_insert_policy ON "OutboxMessages"
                    FOR INSERT
                    WITH CHECK (
                        current_setting('app.bypass_rls', true) = 'on'
                        OR NULLIF(current_setting('app.current_tenant_id', true), '') IS NOT NULL
                    );

                CREATE POLICY outbox_messages_system_select_policy ON "OutboxMessages"
                    FOR SELECT
                    USING (current_setting('app.bypass_rls', true) = 'on');

                CREATE POLICY outbox_messages_system_update_policy ON "OutboxMessages"
                    FOR UPDATE
                    USING (current_setting('app.bypass_rls', true) = 'on')
                    WITH CHECK (current_setting('app.bypass_rls', true) = 'on');

                CREATE POLICY outbox_messages_system_delete_policy ON "OutboxMessages"
                    FOR DELETE
                    USING (current_setting('app.bypass_rls', true) = 'on');
                """);

            // 4. Optional least-privilege non-superuser role (enforces RLS even without superuser bypass)
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'teamflow_app') THEN
                        CREATE ROLE teamflow_app NOLOGIN NOSUPERUSER NOBYPASSRLS;
                    END IF;
                    GRANT USAGE ON SCHEMA public TO teamflow_app;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO teamflow_app;
                EXCEPTION WHEN insufficient_privilege THEN
                    -- Gracefully skip role creation on managed cloud databases without CREATEROLE privilege
                    NULL;
                END
                $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP POLICY IF EXISTS projects_tenant_isolation ON projects;
                ALTER TABLE projects NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE projects DISABLE ROW LEVEL SECURITY;

                DROP POLICY IF EXISTS tasks_tenant_isolation ON tasks;
                ALTER TABLE tasks NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE tasks DISABLE ROW LEVEL SECURITY;

                DROP POLICY IF EXISTS comments_tenant_isolation ON comments;
                ALTER TABLE comments NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE comments DISABLE ROW LEVEL SECURITY;

                DROP POLICY IF EXISTS teams_tenant_isolation ON teams;
                ALTER TABLE teams NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE teams DISABLE ROW LEVEL SECURITY;

                DROP POLICY IF EXISTS team_members_tenant_isolation ON team_members;
                ALTER TABLE team_members NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE team_members DISABLE ROW LEVEL SECURITY;

                DROP POLICY IF EXISTS organizations_tenant_isolation ON organizations;
                ALTER TABLE organizations NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE organizations DISABLE ROW LEVEL SECURITY;

                DROP POLICY IF EXISTS organization_members_tenant_isolation ON organization_members;
                ALTER TABLE organization_members NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE organization_members DISABLE ROW LEVEL SECURITY;

                DROP POLICY IF EXISTS refresh_tokens_user_isolation ON refresh_tokens;
                ALTER TABLE refresh_tokens NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE refresh_tokens DISABLE ROW LEVEL SECURITY;

                DROP POLICY IF EXISTS users_tenant_isolation ON users;
                ALTER TABLE users NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE users DISABLE ROW LEVEL SECURITY;

                DROP POLICY IF EXISTS outbox_messages_insert_policy ON "OutboxMessages";
                DROP POLICY IF EXISTS outbox_messages_system_select_policy ON "OutboxMessages";
                DROP POLICY IF EXISTS outbox_messages_system_update_policy ON "OutboxMessages";
                DROP POLICY IF EXISTS outbox_messages_system_delete_policy ON "OutboxMessages";
                ALTER TABLE "OutboxMessages" NO FORCE ROW LEVEL SECURITY;
                ALTER TABLE "OutboxMessages" DISABLE ROW LEVEL SECURITY;
                """);
        }
    }
}
