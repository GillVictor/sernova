namespace ServNova.SharedKernel;

/// <summary>PascalCase to snake_case, for the names of tables, columns and constraints in PostgreSQL.</summary>
public static class SnakeCase
{
    public static string Convert(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var result = new System.Text.StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0 && StartsNewWord(name, i))
                result.Append('_');
            result.Append(char.ToLowerInvariant(c));
        }

        return result.ToString();
    }

    // A capital starts a word after a lower-case letter or a digit ("CreatedAt", "Address2Line"), or when it
    // ends an acronym ("IPAddress": the A begins "Address"). Never right after an underscore.
    private static bool StartsNewWord(string name, int i)
    {
        var previous = name[i - 1];
        if (previous == '_') return false;
        if (char.IsLower(previous) || char.IsDigit(previous)) return true;
        return char.IsUpper(previous) && i + 1 < name.Length && char.IsLower(name[i + 1]);
    }
}
