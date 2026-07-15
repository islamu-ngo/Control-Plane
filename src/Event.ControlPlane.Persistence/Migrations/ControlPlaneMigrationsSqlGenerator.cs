// ABOUTME: Repairs one malformed historical dedicated-preview migration during PostgreSQL SQL generation.
// ABOUTME: Keeps applied migration source immutable while producing the column required by its existing constraint and current model.

using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure.Internal;
using Npgsql.EntityFrameworkCore.PostgreSQL.Migrations;

namespace Event.ControlPlane.Persistence.Migrations;

#pragma warning disable EF1001
public sealed class ControlPlaneMigrationsSqlGenerator(
    MigrationsSqlGeneratorDependencies dependencies,
    INpgsqlSingletonOptions npgsqlSingletonOptions)
    : NpgsqlMigrationsSqlGenerator(dependencies, npgsqlSingletonOptions)
{
    protected override void Generate(
        CreateTableOperation operation,
        IModel? model,
        MigrationCommandListBuilder builder,
        bool terminate = true)
    {
        if (operation.Name == "client_onboarding_dedicated_previews"
            && operation.CheckConstraints.Any(constraint =>
                constraint.Name == "ck_client_onboarding_dedicated_previews_contract")
            && operation.Columns.All(column => column.Name != "deployment_revision"))
        {
            operation.Columns.Add(new AddColumnOperation
            {
                Name = "deployment_revision",
                Table = operation.Name,
                Schema = operation.Schema,
                ClrType = typeof(long),
                ColumnType = "bigint",
                IsNullable = false
            });
        }

        base.Generate(operation, model, builder, terminate);
    }
}
#pragma warning restore EF1001
