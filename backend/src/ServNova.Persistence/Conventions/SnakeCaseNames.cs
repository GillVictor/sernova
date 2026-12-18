using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using ServNova.SharedKernel;

namespace ServNova.Persistence.Conventions;

/// <summary>
/// Database names in snake_case (PostgreSQL habit): tables, columns, keys and indexes. The C# names stay
/// PascalCase. Foreign keys included.
/// </summary>
internal static class SnakeCaseNamesExtensions
{
    public static void ApplySnakeCaseNames(this ModelBuilder modelBuilder)
    {
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            var tableName = entity.GetTableName();
            if (tableName is null) continue;

            entity.SetTableName(SnakeCase.Convert(tableName));
            var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());

            foreach (var property in entity.GetProperties())
                property.SetColumnName(SnakeCase.Convert(property.GetColumnName(table) ?? property.Name));

            foreach (var key in entity.GetKeys())
            {
                var name = key.GetName();
                if (name is not null) key.SetName(SnakeCase.Convert(name));
            }

            foreach (var foreignKey in entity.GetForeignKeys())
            {
                var name = foreignKey.GetConstraintName();
                if (name is not null) foreignKey.SetConstraintName(SnakeCase.Convert(name));
            }

            foreach (var index in entity.GetIndexes())
            {
                var name = index.GetDatabaseName();
                if (name is not null) index.SetDatabaseName(SnakeCase.Convert(name));
            }
        }
    }
}
