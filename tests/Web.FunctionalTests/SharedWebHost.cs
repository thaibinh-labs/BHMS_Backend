namespace BHMS_Backend.Web.FunctionalTests;

/// <summary>
/// One test host for tests that only send requests and read responses. Starting a host costs
/// about 1.4 s, so parameterized tests share this one. A test that reads the log sink or probe
/// state, or changes configuration, builds its own <see cref="ProblemDetailsWebApiFactory"/>.
/// </summary>
[SetUpFixture]
public sealed class SharedWebHost
{
    private static ProblemDetailsWebApiFactory? s_factory;

    internal static ProblemDetailsWebApiFactory Factory => s_factory ??= new();

    [OneTimeTearDown]
    public async Task DisposeAsync()
    {
        if (s_factory is not null)
        {
            await s_factory.DisposeAsync();
        }
    }
}
