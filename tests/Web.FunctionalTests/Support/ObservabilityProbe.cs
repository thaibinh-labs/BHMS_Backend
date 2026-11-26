using System.Diagnostics;
using BHMS_Backend.Application.Common.Interfaces;
using MediatR;

namespace BHMS_Backend.Web.FunctionalTests.Support;

internal sealed record SensitiveObservabilityRequest(
    string Password,
    string Token,
    string IdentityDocumentNumber,
    string Address,
    string Proof,
    string Attachment,
    string WorkflowId
) : IRequest<string>, IWorkflowRequest;

internal sealed class SensitiveObservabilityRequestHandler(ObservabilityProbeState state)
    : IRequestHandler<SensitiveObservabilityRequest, string>
{
    public Task<string> Handle(
        SensitiveObservabilityRequest request,
        CancellationToken cancellationToken
    )
    {
        state.ActivityTraceId = Activity.Current?.TraceId.ToString();

        throw new InvalidOperationException(
            $"Npgsql failed with password={request.Password}, token={request.Token}, "
                + $"CCCD={request.IdentityDocumentNumber}, address={request.Address}, "
                + $"proof={request.Proof}, attachment={request.Attachment}"
        );
    }
}

internal sealed class ObservabilityProbeState
{
    internal string? ActivityTraceId { get; set; }
}
