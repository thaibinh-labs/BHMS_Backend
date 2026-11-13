namespace BHMS_Backend.Web.FunctionalTests;

/// <summary>
/// One test host for tests that only send requests and read responses, because starting a host
/// dominates their run time. A test that reads the log sink or probe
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
