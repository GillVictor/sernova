using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Catalog.Domain;
using ServNova.Platform;

namespace ServNova.Persistence.Seed;

/// <summary>
/// Loads docs/reference/seed (countries, localities, permissions, parameters). Replayable (no duplicate, a
/// description is updated, a changed parameter value is kept) and all or nothing. Outside development a
/// locality whose coordinates are not verified is refused (OP-45).
/// </summary>
public sealed class ReferenceDataSeeder(ServNovaDbContext db, TimeProvider clock)
{
    public async Task SeedAsync(bool allowUnverifiedCoordinates, CancellationToken cancellationToken = default)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await SeedCountriesAsync(cancellationToken);
            await SeedLocalitiesAsync(allowUnverifiedCoordinates, cancellationToken);
            await SeedPermissionsAsync(cancellationToken);
            await SeedParametersAsync(cancellationToken);
            await SeedCategoriesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }

    private async Task SeedCountriesAsync(CancellationToken cancellationToken)
    {
        var existing = await db.Countries.ToDictionaryAsync(c => c.Code, cancellationToken);
        foreach (var row in Csv.Read("countries.csv"))
        {
            var operators = row["mobile_operators"].Split(';').Select(Enum.Parse<MobileMoneyOperator>).ToList();
            if (existing.TryGetValue(row["code"], out var country))
                country.SetMobileOperators(clock, operators);
            else
                db.Countries.Add(new Country(clock, row["code"], row["name"], row["currency"], row["phone_prefix"], operators));
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Cities, then their quarters (D92). A place already there takes the coordinates of the file.</summary>
    private static readonly string[] LocalityFiles = ["congo-localities.csv", "congo-districts.csv", "cameroon-localities.csv", "cameroon-districts.csv"];

    /// <summary>OP-45: a place whose coordinates were not checked against a source stays out of production.</summary>
    public static void EnsureVerified(string city, string status, bool allowUnverified)
    {
        if (!allowUnverified && status != "verifie")
            throw new InvalidOperationException($"The coordinates of {city} are not verified (OP-45): refused outside development.");
    }

    private async Task SeedLocalitiesAsync(bool allowUnverified, CancellationToken cancellationToken)
    {
        var countries = await db.Countries.ToDictionaryAsync(c => c.Code, c => c.Id, cancellationToken);
        var existing = await db.Locations.ToDictionaryAsync(l => (l.CountryId, l.CityKeyValue, l.DistrictKey), cancellationToken);
        foreach (var row in LocalityFiles.SelectMany(Csv.Read))
        {
            if (row["coord_status"] == "a renseigner")
                continue; // no coordinates yet: loaded once they are filled in
            EnsureVerified(row["city"], row["coord_status"], allowUnverified);
            var location = new Location(clock, countries[row["country_code"]], row["city"], row["district"],
                decimal.Parse(row["latitude"], CultureInfo.InvariantCulture), decimal.Parse(row["longitude"], CultureInfo.InvariantCulture));
            var key = (location.CountryId, location.CityKeyValue, location.DistrictKey);
            if (existing.TryGetValue(key, out var known))
            {
                known.MoveTo(clock, location.Latitude, location.Longitude);
                continue;
            }

            existing.Add(key, location);
            db.Locations.Add(location);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedPermissionsAsync(CancellationToken cancellationToken)
    {
        var existing = await db.Permissions.ToDictionaryAsync(p => p.Code, cancellationToken);
        foreach (var row in Csv.Read("permissions.csv"))
        {
            if (existing.TryGetValue(row["code"], out var permission))
                permission.Describe(clock, row["description"]);
            else
                db.Permissions.Add(new Permission(clock, row["code"], row["description"]));
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task SeedParametersAsync(CancellationToken cancellationToken)
    {
        var existing = await db.Parameters.ToDictionaryAsync(p => p.Key, cancellationToken);
        foreach (var row in Csv.Read("parameters.csv"))
            if (!existing.ContainsKey(row["key"])) // a value changed by an administrator is never overwritten
                db.Parameters.Add(new PlatformParameter(clock, row["key"], row["value"], row["unit"], row["description"]));
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Categories by path ("Services à domicile/Couture et retouches"); a category renamed or added by an administrator stays.</summary>
    private async Task SeedCategoriesAsync(CancellationToken cancellationToken)
    {
        var all = await db.Categories.ToListAsync(cancellationToken);
        foreach (var row in Csv.Read("categories.csv"))
        {
            var names = row["path"].Split('/');
            Category? parent = null;
            for (var i = 0; i < names.Length; i++)
            {
                var key = names[i].Trim().ToLowerInvariant();
                var existing = all.SingleOrDefault(c => c.ParentId == parent?.Id && c.NameKey == key);
                if (existing is null)
                {
                    if (i < names.Length - 1)
                        throw new InvalidOperationException($"categories.csv: the parent of {row["path"]} comes first.");
                    var order = int.Parse(row["order"], CultureInfo.InvariantCulture);
                    var level = Enum.Parse<RequiredLevel>(row["min_level"]);
                    existing = parent is null
                        ? Category.Root(clock, names[i], order, Enum.Parse<ServiceFamily>(row["family"]), level)
                        : Category.Under(clock, parent, names[i], order, level);
                    db.Categories.Add(existing);
                    all.Add(existing);
                }

                parent = existing;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Minimal CSV reader for the seed files: header line, comma separator, double quotes around a field.</summary>
internal static class Csv
{
    public static IEnumerable<Dictionary<string, string>> Read(string name)
    {
        using var stream = typeof(Csv).Assembly.GetManifestResourceStream("ServNova.Seed." + name)
            ?? throw new InvalidOperationException($"The seed file {name} is not embedded.");
        using var reader = new StreamReader(stream);
        var header = Split(reader.ReadLine() ?? string.Empty);
        var rows = new List<Dictionary<string, string>>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Trim().Length == 0)
                continue;
            var fields = Split(line);
            rows.Add(header.Select((h, i) => (h, v: i < fields.Count ? fields[i] : string.Empty))
                .ToDictionary(p => p.h, p => p.v, StringComparer.Ordinal));
        }

        return rows;
    }

    private static List<string> Split(string line)
    {
        var fields = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else current.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { fields.Add(current.ToString()); current.Clear(); }
            else current.Append(c);
        }

        fields.Add(current.ToString());
        return fields;
    }
}
