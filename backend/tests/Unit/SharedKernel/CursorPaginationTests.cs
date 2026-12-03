using ServNova.SharedKernel.Pagination;

namespace ServNova.Unit.Tests.SharedKernel;

/// <summary>Conventions "Pagination": limit (default 20, max 100) and an opaque cursor; answer {items, nextCursor}.</summary>
public class CursorPaginationTests
{
    [Theory]
    [InlineData("2026-12-01T09:30:00Z|0192f8e0-0000-7000-8000-000000000001")]
    [InlineData("a")]
    [InlineData("é/+=?& très long avec des accents et des symboles")]
    public void A_cursor_survives_a_round_trip(string payload)
    {
        var cursor = Cursor.Encode(payload);

        Assert.True(Cursor.TryDecode(cursor, out var decoded));
        Assert.Equal(payload, decoded);
    }

    [Fact]
    public void A_cursor_is_url_safe_and_does_not_show_its_content()
    {
        var cursor = Cursor.Encode("2026-12-01T09:30:00Z|secret-ordering-key?");

        Assert.DoesNotContain('+', cursor);
        Assert.DoesNotContain('/', cursor);
        Assert.DoesNotContain('=', cursor);
        Assert.DoesNotContain("secret", cursor);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a cursor!")]
    [InlineData("AAAA")]
    public void A_missing_or_tampered_cursor_is_refused_without_an_exception(string? cursor)
    {
        Assert.False(Cursor.TryDecode(cursor, out var payload));
        Assert.Null(payload);
    }

    [Fact]
    public void A_cursor_cut_in_the_middle_is_refused()
    {
        var cursor = Cursor.Encode("some ordering key");

        Assert.False(Cursor.TryDecode(cursor[..^3], out _));
    }

    [Theory]
    [InlineData(null, 20)]
    [InlineData(20, 20)]
    [InlineData(1, 1)]
    [InlineData(100, 100)]
    [InlineData(101, 100)]
    [InlineData(5_000, 100)]
    [InlineData(0, 1)]
    [InlineData(-7, 1)]
    public void The_limit_defaults_to_20_and_stays_between_1_and_100(int? asked, int expected)
    {
        Assert.Equal(expected, PageRequest.NormalizeLimit(asked));
    }

    [Fact]
    public void One_more_item_than_the_limit_means_there_is_a_next_page()
    {
        var fetched = Enumerable.Range(1, 4).ToList(); // limit 3 + 1 extra

        var page = CursorPage.From(fetched, limit: 3, item => $"key-{item}");

        Assert.Equal([1, 2, 3], page.Items);
        Assert.NotNull(page.NextCursor);
        Assert.True(Cursor.TryDecode(page.NextCursor, out var payload));
        Assert.Equal("key-3", payload); // the cursor points after the last item kept
    }

    [Theory]
    [InlineData(3)]
    [InlineData(2)]
    [InlineData(0)]
    public void No_extra_item_means_last_page(int count)
    {
        var fetched = Enumerable.Range(1, count).ToList();

        var page = CursorPage.From(fetched, limit: 3, item => $"key-{item}");

        Assert.Equal(fetched, page.Items);
        Assert.Null(page.NextCursor);
    }
}
