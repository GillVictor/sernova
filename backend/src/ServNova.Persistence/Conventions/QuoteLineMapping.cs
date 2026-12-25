using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ServNova.Modules.Transactions.Domain;

namespace ServNova.Persistence.Conventions;

/// <summary>LigneDevis (D91): the same columns and checks for each owner (a proposal, a prestation, a supplementary quote).</summary>
public static class QuoteLineMapping
{
    public static void QuoteLines<TOwner>(this OwnedNavigationBuilder<TOwner, QuoteLine> line, string table, string schema, string ownerKey)
        where TOwner : class
    {
        ArgumentNullException.ThrowIfNull(line);
        line.WithOwner().HasForeignKey(ownerKey);
        // A generated key: replacing the lines of a proposal deletes the old rows and adds new ones at the same positions.
        line.Property<long>("Id").ValueGeneratedOnAdd();
        line.HasKey("Id");
        line.Property(l => l.Designation).IsRequired().HasMaxLength(QuoteLine.MaxDesignationLength);
        line.Ignore(l => l.Total);
        line.ToTable(table, schema, t =>
        {
            t.HasCheckConstraint($"ck_{table}_quantity", $"quantity BETWEEN 1 AND {QuoteLine.MaxQuantity}");
            t.HasCheckConstraint($"ck_{table}_unit_price", "unit_price > 0");
        });
    }
}
