using System.Net.Mail;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ServNova.Modules.Accounts.Domain;
using ServNova.Modules.Accounts.Infrastructure;
using ServNova.SharedKernel;

namespace ServNova.Modules.Accounts.Features.Auth;

/// <summary>Rules shared by the account routes (S1-T3 point 3, S1-T4).</summary>
public static class AccountRules
{
    public const string DefaultLanguage = "fr";

    public static IRuleBuilderOptions<T, string> DisplayName<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty()
            .Must(v => v is null || v.Trim().Length is > 0 and <= User.MaxDisplayNameLength).WithErrorCode(FieldCodes.TooLong)
            .Must(v => v is null || !v.Any(char.IsControl)).WithErrorCode(FieldCodes.Invalid);

    public static IRuleBuilderOptions<T, string> Language<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().Equal(DefaultLanguage).WithErrorCode(FieldCodes.Invalid);

    public static IRuleBuilderOptions<T, string?> Email<T>(this IRuleBuilder<T, string?> rule) =>
        rule.MaximumLength(User.MaxEmailLength)
            .Must(v => string.IsNullOrWhiteSpace(v) || IsEmail(v.Trim())).WithErrorCode(FieldCodes.Invalid);

    /// <summary>Trimmed address, or null when empty; refuses a malformed address.</summary>
    public static string? NormalizeEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return null;
        email = email.Trim();
        return IsEmail(email) ? email : throw DomainException.Invalid("email");
    }

    private static bool IsEmail(string email) =>
        MailAddress.TryCreate(email, out var parsed) && parsed.Address == email && parsed.Host.Contains('.', StringComparison.Ordinal);

    /// <summary>E-mails are unique without regard to case (409 EMAIL_ALREADY_USED); one's own address is not a duplicate.</summary>
    public static async Task EnsureEmailFreeAsync(IAccountsDb db, string? email, Guid? self, CancellationToken cancellationToken)
    {
        if (email is null)
            return;
        var lower = email.ToLowerInvariant();
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower(), which the unique index uses
        if (await db.Users.AnyAsync(u => u.Email != null && u.Email.ToLower() == lower && u.Id != self, cancellationToken))
#pragma warning restore CA1304, CA1311, CA1862
            throw new DomainException("EMAIL_ALREADY_USED");
    }
}
