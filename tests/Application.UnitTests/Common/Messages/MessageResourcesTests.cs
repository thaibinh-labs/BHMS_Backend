using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Messages;
using BHMS_Backend.Application.Users.Messages;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Messages;

public sealed class MessageResourcesTests
{
    [Test]
    public void VietnameseSatellitesShouldBeCompleteAndPreserveCompositeArguments()
    {
        var assembly = typeof(CommonMessages).Assembly;
        var owners = assembly
            .GetTypes()
            .Where(type =>
                type.Namespace?.EndsWith(".Messages", StringComparison.Ordinal) == true
                && type.Name.EndsWith("Messages", StringComparison.Ordinal)
            );
        foreach (var owner in owners)
        {
            var manager = new ResourceManager(owner.FullName!, assembly);
            using var neutral = manager.GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
            var entries = neutral.Cast<DictionaryEntry>().ToArray();
            if (owner.Name == "AuditDisplayMessages")
            {
                foreach (var entry in entries)
                {
                    manager
                        .GetString((string)entry.Key, CultureInfo.GetCultureInfo("vi"))
                        .ShouldBe(entry.Value);
                }
                continue;
            }

            using var translated = manager.GetResourceSet(
                CultureInfo.GetCultureInfo("vi"),
                true,
                false
            );
            translated.ShouldNotBeNull(owner.FullName);
            var translatedEntries = translated.Cast<DictionaryEntry>().ToArray();
            translatedEntries
                .Select(entry => (string)entry.Key)
                .ShouldBe(entries.Select(entry => (string)entry.Key), ignoreOrder: true);
            foreach (var entry in entries)
            {
                var vietnamese = translated.GetString((string)entry.Key);
                vietnamese.ShouldNotBeNullOrWhiteSpace();
                CompositeArguments(vietnamese)
                    .ShouldBe(CompositeArguments((string)entry.Value!), ignoreOrder: true);
            }
        }
    }

    private static string[] CompositeArguments(string template)
    {
        var format = CompositeFormat.Parse(template);
        var arguments = new List<string>();
        var probes = Enumerable
            .Range(0, format.MinimumArgumentCount)
            .Select(index => (object)new FormatProbe(index, arguments))
            .ToArray();
        _ = string.Format(CultureInfo.InvariantCulture, template, probes);
        return arguments.ToArray();
    }

    private sealed class FormatProbe(int index, List<string> arguments) : IFormattable
    {
        public string ToString(string? format, IFormatProvider? formatProvider)
        {
            arguments.Add($"{index}:{format}");
            return "probe";
        }
    }

    [TestCase("vi")]
    [TestCase("vi-VN")]
    public void RepresentativeTranslationsShouldResolveWithoutChangingInvariantArguments(
        string language
    )
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            CommonMessages.ConcurrencyConflict.ShouldBe(
                "Dữ liệu đã thay đổi đồng thời. Hãy tải lại rồi thử lại."
            );
            MessageText
                .Format(PropertyMessages.NameTooLong, 200)
                .ShouldBe("Tên không được vượt quá 200 ký tự.");
            MessageText
                .Format(
                    CommonMessages.NotFound,
                    Guid.Parse("01234567-89ab-cdef-0123-456789abcdef"),
                    "Room"
                )
                .ShouldBe(
                    "Không tìm thấy đối tượng 01234567-89ab-cdef-0123-456789abcdef, mã tài nguyên: Room"
                );
            ApplicationErrors.Concurrency().Kind.ShouldBe(ApplicationErrorKind.Concurrency);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [TestCase("en")]
    [TestCase("vi")]
    [TestCase("vi-VN")]
    public void MessageResourcesShouldResolveThroughEveryTypedAccessor(string culture)
    {
        var assembly = typeof(CommonMessages).Assembly;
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
                const BindingFlags flags =
                    BindingFlags.Static
                    | BindingFlags.Public
                    | BindingFlags.NonPublic
                    | BindingFlags.DeclaredOnly;
                var properties = owner
                    .GetProperties(flags)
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
                        .ShouldBe(resources.GetString(property.Name, CultureInfo.CurrentUICulture));
                }
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [TestCase("en")]
    public void RepresentativeFixedMessageShouldPreserveTheEnglishBaseline(string culture)
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            CommonMessages.ConcurrencyConflict.ShouldBe(
                "The resource changed concurrently. Reload and retry."
            );
        }
        finally
        {
            CultureInfo.CurrentUICulture = originalCulture;
        }
    }

    [TestCase("en")]
    public void FormattedMessagesShouldPreserveArgumentsGuidFormatAndEnglishLimits(string culture)
    {
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUICulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            MessageText
                .Format(
                    CommonMessages.NotFound,
                    Guid.Parse("01234567-89ab-cdef-0123-456789abcdef"),
                    "Property"
                )
                .ShouldBe(
                    "Queried object 01234567-89ab-cdef-0123-456789abcdef was not found, Key: Property"
                );
            MessageText
                .Format(PropertyMessages.CodeTooLong, 32)
                .ShouldBe("Code must not exceed 32 characters.");
            MessageText
                .Format(PropertyMessages.NameTooLong, 200)
                .ShouldBe("Name must not exceed 200 characters.");
            MessageText
                .Format(PropertyMessages.AddressTooLong, 500)
                .ShouldBe("Address must not exceed 500 characters.");
            MessageText
                .Format(PropertyMessages.DescriptionTooLong, 2000)
                .ShouldBe("Description must not exceed 2000 characters.");
            MessageText
                .Format(UserMessages.AccountTextRequired, 256)
                .ShouldBe(
                    "A value of at most 256 characters without control characters is required."
                );
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUICulture;
        }
    }

    [Test]
    public void MissingKeyShouldUseStandardResourceLookupBehavior()
    {
        CommonMessages.ResourceManager.GetString("MissingKey").ShouldBeNull();
    }

    [Test]
    public void MissingManifestShouldRemainAProgrammingFault()
    {
        var resources = new ResourceManager(
            "Missing.Message.Manifest",
            typeof(CommonMessages).Assembly
        );
        Should.Throw<MissingManifestResourceException>(() => resources.GetString("MissingKey"));
    }

    [TestCase("{1}")]
    [TestCase("{0")]
    public void BrokenCompositeTemplatesShouldFailWithoutEchoingArguments(string template)
    {
        var exception = Should.Throw<FormatException>(() =>
            MessageText.Format(template, "private-value")
        );
        exception.Message.ShouldNotContain("private-value");
    }

    [Test]
    public void FormattingShouldBeInvariantAndSupportNullableArguments()
    {
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            MessageText.Format("{0:0.0}|{1}", 1234.5m, null).ShouldBe("1234.5|");
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }
}
