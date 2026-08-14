using BHMS_Backend.Web.Infrastructure;

namespace BHMS_Backend.Web.FunctionalTests;

public class BrowserCorsOptionsTests
{
    [TestCase("")]
    [TestCase("*")]
    [TestCase("https://app.bhms.test/")]
    [TestCase("https://app.bhms.test/path")]
    [TestCase("ftp://app.bhms.test")]
    public void UnsafeOriginShouldFailConfigurationValidation(string origin)
    {
        var options = new BrowserCorsOptions { AllowedOrigins = [origin] };

        BrowserCorsOptions.AreValid(options).ShouldBeFalse();
    }

    [Test]
    public void HttpAndHttpsOriginsWithoutPathsShouldPassConfigurationValidation()
    {
        var options = new BrowserCorsOptions
        {
            AllowedOrigins =
            [
                "https://app.bhms.test",
                "http://localhost:5173",
            ],
        };

        BrowserCorsOptions.AreValid(options).ShouldBeTrue();
    }
}
