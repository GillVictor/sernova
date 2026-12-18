using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServNova.SharedKernel;

namespace ServNova.Persistence.Conventions;

/// <summary>
/// Enumerations are stored as their name (text) with a CHECK listing the allowed values: the database
/// stays readable and refuses a value the code does not know (data dictionary, "Énumérations").
/// </summary>
internal static class EnumColumns
{
    public static PropertyBuilder<TEnum> AsText<TEntity, TEnum>(
        this EntityTypeBuilder<TEntity> builder, System.Linq.Expressions.Expression<Func<TEntity, TEnum>> property, string column)
        where TEntity : class
        where TEnum : struct, Enum
    {
        AddCheck<TEntity, TEnum>(builder, column);
        return builder.Property(property).HasConversion<string>().HasMaxLength(MaxLength<TEnum>());
    }

    public static PropertyBuilder<TEnum?> AsText<TEntity, TEnum>(
        this EntityTypeBuilder<TEntity> builder, System.Linq.Expressions.Expression<Func<TEntity, TEnum?>> property, string column)
        where TEntity : class
        where TEnum : struct, Enum
    {
        AddCheck<TEntity, TEnum>(builder, column);
        return builder.Property(property).HasConversion<string?>().HasMaxLength(MaxLength<TEnum>());
    }

    private static void AddCheck<TEntity, TEnum>(EntityTypeBuilder<TEntity> builder, string column)
        where TEntity : class
        where TEnum : struct, Enum
    {
        var values = string.Join(", ", Enum.GetNames<TEnum>().Select(n => "'" + n + "'"));
        var table = builder.Metadata.GetTableName() ?? SnakeCase.Convert(typeof(TEntity).Name); // ToTable comes first in each configuration
        builder.ToTable(t => t.HasCheckConstraint($"ck_{table}_{column}", $"{column} IN ({values})"));
    }

    private static int MaxLength<TEnum>()
        where TEnum : struct, Enum => Math.Max(20, Enum.GetNames<TEnum>().Max(n => n.Length));
}
