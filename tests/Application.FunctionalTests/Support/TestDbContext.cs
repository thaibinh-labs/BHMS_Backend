using BHMS_Backend.Application.Common.Interfaces;

namespace BHMS_Backend.Application.FunctionalTests.Support;

/// <summary>
/// Wraps the IApplicationDbContext that requests resolve, so a test can inject a fault or a pause
/// into a command that runs through the real pipeline. The wrapper applies to the calling async
/// flow until the returned scope is disposed.
/// </summary>
internal static class TestDbContext
{
    private static readonly AsyncLocal<Func<IApplicationDbContext, IApplicationDbContext>?> s_wrap =
        new();

    public static IDisposable Use(Func<IApplicationDbContext, IApplicationDbContext> wrap)
    {
        var previous = s_wrap.Value;
        s_wrap.Value = wrap;
        return new Restore(previous);
    }

    internal static IApplicationDbContext Resolve(IApplicationDbContext inner) =>
        s_wrap.Value?.Invoke(inner) ?? inner;

    private sealed class Restore(Func<IApplicationDbContext, IApplicationDbContext>? previous)
        : IDisposable
    {
        public void Dispose() => s_wrap.Value = previous;
    }
}
