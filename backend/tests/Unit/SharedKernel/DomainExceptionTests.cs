using ServNova.SharedKernel;

namespace ServNova.Unit.Tests.SharedKernel;

/// <summary>A business refusal carries a stable code from the "Erreurs" sheet of the contract.</summary>
public class DomainExceptionTests
{
    [Fact]
    public void Carries_its_code_and_its_message()
    {
        var error = new DomainException("VERSION_CONFLICT", "La version a changé.");

        Assert.Equal("VERSION_CONFLICT", error.Code);
        Assert.Equal("La version a changé.", error.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("version_conflict")]
    [InlineData("Version Conflict")]
    [InlineData("1BAD")]
    public void Refuses_a_code_that_is_not_upper_snake_case(string code)
    {
        Assert.Throws<ArgumentException>(() => { _ = new DomainException(code, "message"); });
    }

    [Fact]
    public void Can_wrap_an_inner_exception()
    {
        var inner = new InvalidOperationException("inner");

        var error = new DomainException("VALIDATION_FAILED", "message", inner);

        Assert.Same(inner, error.InnerException);
    }
}
