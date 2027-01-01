using OrchardCore.Data.Migration;
using PV.OrchardCore.AI.Core.Models;

namespace PV.OrchardCore.AI.Core.Migrations;

/// <summary>
/// Vytvoří tabulku denních součtů spotřeby.
/// </summary>
public sealed class AIUsageMigrations : DataMigration
{
    /// <summary>Založí tabulku a index podle dne.</summary>
    /// <returns>Číslo verze migrace.</returns>
    public async Task<int> CreateAsync()
    {
        await SchemaBuilder.CreateTableAsync(AIUsageDaily.TableName, table => table
            .Column<int>("Id", column => column.PrimaryKey().Identity())
            .Column<string>(nameof(AIUsageDaily.Day), column => column.NotNull().WithLength(10))
            .Column<string>(nameof(AIUsageDaily.ModuleId), column => column.NotNull().WithLength(255))
            .Column<string>(nameof(AIUsageDaily.ConnectionName), column => column.NotNull().WithLength(255))
            .Column<string>(nameof(AIUsageDaily.ModelName), column => column.NotNull().WithLength(255))
            .Column<int>(nameof(AIUsageDaily.ModelType), column => column.NotNull())
            .Column<bool>(nameof(AIUsageDaily.IsBatch), column => column.NotNull())
            .Column<long>(nameof(AIUsageDaily.Requests), column => column.NotNull())
            .Column<long>(nameof(AIUsageDaily.RequestsWithoutUsage), column => column.NotNull())
            .Column<long>(nameof(AIUsageDaily.InputTokens), column => column.NotNull())
            .Column<long>(nameof(AIUsageDaily.OutputTokens), column => column.NotNull()));

        await SchemaBuilder.AlterTableAsync(AIUsageDaily.TableName, table => table
            .CreateIndex("IDX_PV_AIUsageDaily_Day", nameof(AIUsageDaily.Day)));

        return 1;
    }
}
