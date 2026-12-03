using ServNova.SharedKernel;

namespace ServNova.Unit.Tests.SharedKernel;

/// <summary>Database names are snake_case (journal_action, created_at); the C# names stay PascalCase.</summary>
public class SnakeCaseTests
{
    [Theory]
    [InlineData("Id", "id")]
    [InlineData("CreatedAt", "created_at")]
    [InlineData("ModifiedAt", "modified_at")]
    [InlineData("JournalAction", "journal_action")]
    [InlineData("UserId", "user_id")]
    [InlineData("IPAddress", "ip_address")]
    [InlineData("HTTPServer", "http_server")]
    [InlineData("ABC", "abc")]
    [InlineData("A", "a")]
    [InlineData("Address2Line", "address2_line")]
    [InlineData("TwoWords_AndMore", "two_words_and_more")]
    [InlineData("already_snake", "already_snake")]
    [InlineData("", "")]
    public void Converts_a_PascalCase_name(string name, string expected)
    {
        Assert.Equal(expected, SnakeCase.Convert(name));
    }

    [Fact]
    public void Refuses_a_missing_name()
    {
        Assert.Throws<ArgumentNullException>(() => { _ = SnakeCase.Convert(null!); });
    }

    [Fact]
    public void Is_stable_when_applied_twice()
    {
        Assert.Equal("created_at", SnakeCase.Convert(SnakeCase.Convert("CreatedAt")));
    }
}
