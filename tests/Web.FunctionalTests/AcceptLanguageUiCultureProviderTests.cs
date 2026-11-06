using BHMS_Backend.Web.Infrastructure.Localization;
using Microsoft.AspNetCore.Http;

namespace BHMS_Backend.Web.FunctionalTests;

public sealed class AcceptLanguageUiCultureProviderTests
{
    [TestCase("vi;q=0,en;q=0.5", "en")]
    [TestCase("vi;q=0.5,en;q=0.9", "en,vi")]
    [TestCase("vi;q=0.8,en;q=0.8", "vi,en")]
    [TestCase("fr,de,ja,vi", "fr,de,ja,vi")]
    [TestCase("*,vi,en;q=0", "vi")]
    [TestCase("vi;q=0,vi;q=1", "vi")]
    public async Task CandidatesShouldRetainQualityOrderAndExcludeIneligibleRanges(
        string header,
        string expected
    )
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.AcceptLanguage = header;
        var result = await new AcceptLanguageUiCultureProvider().DetermineProviderCultureResult(
            context
        );
        result.ShouldNotBeNull();
        result.UICultures.Select(value => value.ToString()).ShouldBe(expected.Split(','));
        context.Request.Headers.AcceptLanguage.ToString().ShouldBe(header);
    }

    [TestCase("")]
    [TestCase("*")]
    [TestCase("vi;q=0,en;q=0")]
    [TestCase("vi;q=invalid,en")]
    [TestCase("vi;q=1.1")]
    [TestCase("vi;q=-1")]
    [TestCase("vi;q=0.1234")]
    [TestCase("vi_VN,en")]
    [TestCase("vi--VN,en")]
    [TestCase("123,en")]
    [TestCase("vi-123456789,en")]
    public async Task MissingOrMalformedPreferencesShouldDeferToDefault(string header)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.AcceptLanguage = header;
        (
            await new AcceptLanguageUiCultureProvider().DetermineProviderCultureResult(context)
        ).ShouldBeNull();
    }

    [Test]
    public async Task BoundsShouldApplyAcrossPhysicalHeaderValues()
    {
        var context = new DefaultHttpContext();
        var provider = new AcceptLanguageUiCultureProvider();
        context.Request.Headers.AcceptLanguage = "vi" + new string(' ', 4094);
        (await provider.DetermineProviderCultureResult(context)).ShouldNotBeNull();
        context.Request.Headers.AcceptLanguage = "vi" + new string(' ', 4095);
        (await provider.DetermineProviderCultureResult(context)).ShouldBeNull();
        context.Request.Headers.AcceptLanguage = string.Join(',', Enumerable.Repeat("vi", 16));
        (await provider.DetermineProviderCultureResult(context)).ShouldNotBeNull();
        context.Request.Headers.AcceptLanguage = new Microsoft.Extensions.Primitives.StringValues([
            string.Join(',', Enumerable.Repeat("vi", 16)),
            "en",
        ]);
        (await provider.DetermineProviderCultureResult(context)).ShouldBeNull();
        context.Request.Headers.AcceptLanguage = new Microsoft.Extensions.Primitives.StringValues([
            new string('x', 4096),
            "en",
        ]);
        (await provider.DetermineProviderCultureResult(context)).ShouldBeNull();
    }
}
