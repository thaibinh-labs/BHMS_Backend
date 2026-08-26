using System.ComponentModel.DataAnnotations;

namespace BHMS_Backend.Infrastructure.Identity;

public sealed class BootstrapOwnerOptions
{
    public const string SectionName = "Identity:BootstrapOwner";

    public bool Enabled { get; init; }

    public string? Email { get; init; }

    public string? Password { get; init; }

    public static bool AreValid(BootstrapOwnerOptions options)
    {
        if (!options.Enabled)
        {
            return string.IsNullOrWhiteSpace(options.Email)
                && string.IsNullOrWhiteSpace(options.Password);
        }

        return !string.IsNullOrWhiteSpace(options.Email)
            && new EmailAddressAttribute().IsValid(options.Email)
            && !string.IsNullOrWhiteSpace(options.Password);
    }
}
