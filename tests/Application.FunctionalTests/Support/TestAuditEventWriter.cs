using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Infrastructure.Auditing;
using Microsoft.Extensions.DependencyInjection;

namespace BHMS_Backend.Application.FunctionalTests.Support;

/// <summary>Writes audit events normally unless a test replaces the writer for its scope.</summary>
internal sealed class TestAuditEventWriter(AuditEventWriter writer) : IAuditEventWriter
{
    internal IAuditEventWriter? Override { get; set; }

    internal IAuditEventWriter Inner => writer;

    internal static TestAuditEventWriter Of(IServiceProvider services) =>
        (TestAuditEventWriter)services.GetRequiredService<IAuditEventWriter>();

    public void StageSucceeded(ValidatedAuditEvent auditEvent) =>
        (Override ?? writer).StageSucceeded(auditEvent);

    public Task WriteDeniedAsync(
        ValidatedAuditEvent auditEvent,
        CancellationToken cancellationToken = default
    ) => (Override ?? writer).WriteDeniedAsync(auditEvent, cancellationToken);
}

internal sealed class RejectingAuditEventWriter : IAuditEventWriter
{
    public void StageSucceeded(ValidatedAuditEvent auditEvent) =>
        throw new InvalidOperationException("Injected audit failure.");

    public Task WriteDeniedAsync(
        ValidatedAuditEvent auditEvent,
        CancellationToken cancellationToken = default
    ) => throw new InvalidOperationException("Injected audit failure.");
}
