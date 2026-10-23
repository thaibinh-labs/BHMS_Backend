using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using BHMS_Backend.Web.Infrastructure.Messages;

namespace BHMS_Backend.Web.FunctionalTests;

public sealed class HttpErrorMessageResourcesTests
{
    [TestCase("en")]
    [TestCase("vi-VN")]
    public void WebMessageResourcesShouldResolveThroughEveryTypedAccessor(string culture)
    {
        var assembly = typeof(HttpErrorMessages).Assembly;
        var owners = assembly
            .GetTypes()
            .Where(type =>
                type.Namespace?.EndsWith(".Messages", StringComparison.Ordinal) == true
                && type.Name.EndsWith("Messages", StringComparison.Ordinal)
            )
            .OrderBy(type => type.FullName)
            .ToArray();
        owners.ShouldNotBeEmpty();
        var manifests = assembly
            .GetManifestResourceNames()
            .Where(name =>
                name.Contains(".Messages.", StringComparison.Ordinal)
                && name.EndsWith(".resources", StringComparison.Ordinal)
            )
            .Select(name => name[..^".resources".Length]);
        manifests.ShouldBe(owners.Select(owner => owner.FullName!), ignoreOrder: true);

        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            foreach (var owner in owners)
            {
                var resources = new ResourceManager(owner.FullName!, assembly);
                using var neutral = resources.GetResourceSet(
                    CultureInfo.InvariantCulture,
                    true,
                    false
                );
                neutral.ShouldNotBeNull();
                var entries = neutral.Cast<DictionaryEntry>().ToArray();
                entries.ShouldNotBeEmpty();
                var properties = owner
                    .GetProperties(
                        BindingFlags.Static
                            | BindingFlags.Public
                            | BindingFlags.NonPublic
                            | BindingFlags.DeclaredOnly
                    )
                    .Where(property => property.PropertyType == typeof(string))
                    .ToArray();
                entries
                    .Select(entry => (string)entry.Key)
                    .ShouldBe(properties.Select(property => property.Name), ignoreOrder: true);
                foreach (var entry in entries)
                {
                    entry.Value.ShouldBeOfType<string>().ShouldNotBeNullOrWhiteSpace();
                }
                foreach (var property in properties)
                {
                    property
                        .GetValue(null)
                        .ShouldBe(resources.GetString(property.Name, CultureInfo.InvariantCulture));
                }
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [TestCase("en")]
    [TestCase("vi-VN")]
    public void LoginMessagesShouldPreserveTheIndependentEnglishBaseline(string culture)
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            HttpErrorMessages.LoginFailedTitle.ShouldBe("Authentication failed");
            HttpErrorMessages.InvalidLoginCredentials.ShouldBe(
                "The login credentials are invalid."
            );
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }
}
