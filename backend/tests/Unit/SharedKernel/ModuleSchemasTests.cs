using ServNova.SharedKernel;

namespace ServNova.Unit.Tests.SharedKernel;

/// <summary>docs/architecture.md: one PostgreSQL schema per module, named after it.</summary>
public class ModuleSchemasTests
{
    [Fact]
    public void There_is_exactly_one_schema_per_module_of_the_architecture()
    {
        Assert.Equal(
            ["accounts", "catalog", "matching", "notifications", "payments", "transactions"],
            ModuleSchemas.All.OrderBy(s => s, StringComparer.Ordinal));
    }

    [Fact]
    public void Schema_names_are_distinct_lower_case_words()
    {
        Assert.Equal(ModuleSchemas.All.Count, ModuleSchemas.All.Distinct().Count());
        Assert.All(ModuleSchemas.All, s => Assert.Equal(s.ToLowerInvariant(), s));
    }
}
