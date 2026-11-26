namespace BHMS_Backend.Application.FunctionalTests.Support;

public abstract class TestBase
{
    [SetUp]
    public async Task SetUp()
    {
        await TestApp.ResetState();
    }
}
