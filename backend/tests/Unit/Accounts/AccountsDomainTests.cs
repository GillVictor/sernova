using Microsoft.Extensions.Options;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.SharedKernel;
using ServNova.Unit.Tests.SharedKernel;

namespace ServNova.Unit.Tests.Accounts;

public class CityKeyTests
{
    [Theory]
    [InlineData("Pointe-Noire", "pointenoire")]
    [InlineData("Pointe Noire", "pointenoire")]
    [InlineData("  pointe noire ", "pointenoire")]
    [InlineData("Kintélé", "kintele")]
    [InlineData("Ma'Campagne", "macampagne")]
    public void The_key_ignores_accents_dashes_spaces_apostrophes_and_case(string name, string key) =>
        Assert.Equal(key, CityKey.Of(name));

    [Theory]
    [InlineData("")]
    [InlineData(" - ")]
    public void A_name_without_letters_is_refused(string name) =>
        Assert.Throws<ArgumentException>(() => CityKey.Of(name));
}

public class PasswordTests
{
    private static PasswordHasher Hasher(int iterations) => new(Options.Create(new AuthSettings { PasswordIterations = iterations }));

    [Fact]
    public void A_hash_is_versioned_salted_and_checks_only_the_right_password()
    {
        var hasher = Hasher(1000);
        var first = hasher.Hash("Un-mot-de-passe-solide");
        var second = hasher.Hash("Un-mot-de-passe-solide");

        Assert.StartsWith("PBKDF2$sha512$1000$", first, StringComparison.Ordinal);
        Assert.NotEqual(first, second);
        Assert.True(hasher.Verify("Un-mot-de-passe-solide", first, out var rehash));
        Assert.False(rehash);
        Assert.False(hasher.Verify("un-mot-de-passe-solide", first, out _));
        Assert.False(hasher.Verify("x", "not-a-hash", out _));
    }

    [Fact]
    public void Raising_the_iterations_asks_for_a_rehash_at_the_next_login()
    {
        var old = Hasher(1000).Hash("Un-mot-de-passe-solide");

        Assert.True(Hasher(2000).Verify("Un-mot-de-passe-solide", old, out var rehash));
        Assert.True(rehash);
    }

    [Theory]
    [InlineData("court", FieldCodes.TooShort)]
    [InlineData("1234567890", FieldCodes.NotAllowed)]
    [InlineData("AZERTYUIOP", FieldCodes.NotAllowed)]
    [InlineData("xx061234567xx", FieldCodes.NotAllowed)]
    public void The_policy_refuses_short_common_or_phone_based_passwords(string password, string code)
    {
        var e = Assert.Throws<DomainException>(() => PasswordPolicy.Check(password, "+242061234567"));
        Assert.Equal(new FieldError("password", code), e.FieldErrors.Single());
    }

    [Fact]
    public void The_policy_has_no_composition_rule()
    {
        PasswordPolicy.Check("une phrase toute simple", "+242061234567");
        PasswordPolicy.Check(new string('a', 9) + "é", "+242061234567");
    }
}

public class SmsCodeTests
{
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public void A_code_works_once()
    {
        var code = new SmsCode(_clock, "+242061234567", SmsPurpose.Verification, new string('a', 64));

        code.Check(_clock, new string('a', 64));

        Assert.Equal("CODE_EXPIRED", Assert.Throws<DomainException>(() => code.Check(_clock, new string('a', 64))).Code);
    }

    [Fact]
    public void The_fifth_wrong_attempt_locks_the_code()
    {
        var code = new SmsCode(_clock, "+242061234567", SmsPurpose.Verification, new string('a', 64));
        for (var i = 0; i < 4; i++)
            Assert.Equal("CODE_INVALID", Assert.Throws<DomainException>(() => code.Check(_clock, new string('b', 64))).Code);

        Assert.Equal("CODE_EXPIRED", Assert.Throws<DomainException>(() => code.Check(_clock, new string('b', 64))).Code);
        Assert.Equal("CODE_EXPIRED", Assert.Throws<DomainException>(() => code.Check(_clock, new string('a', 64))).Code);
    }

    [Fact]
    public void A_code_expires_after_ten_minutes()
    {
        var code = new SmsCode(_clock, "+242061234567", SmsPurpose.Verification, new string('a', 64));
        _clock.Advance(TimeSpan.FromMinutes(10));

        Assert.Equal("CODE_EXPIRED", Assert.Throws<DomainException>(() => code.Check(_clock, new string('a', 64))).Code);
    }
}

public class LocationTests
{
    private readonly ManualTimeProvider _clock = new(DateTimeOffset.UnixEpoch);

    [Fact]
    public void An_empty_district_is_the_city_level_and_keys_are_computed()
    {
        var location = new Location(_clock, Guid.CreateVersion7(), " Pointe-Noire ", "  ", -4.7692m, 11.8664m);

        Assert.Equal("Pointe-Noire", location.City);
        Assert.Null(location.District);
        Assert.Equal("pointenoire", location.CityKeyValue);
    }

    [Theory]
    [InlineData(-90.1, 0, "latitude")]
    [InlineData(0, 180.5, "longitude")]
    public void Coordinates_out_of_range_are_refused(double latitude, double longitude, string field)
    {
        var e = Assert.Throws<DomainException>(() => new Location(_clock, Guid.CreateVersion7(), "Ville", null, (decimal)latitude, (decimal)longitude));
        Assert.Equal(field, e.FieldErrors.Single().Field);
    }
}
