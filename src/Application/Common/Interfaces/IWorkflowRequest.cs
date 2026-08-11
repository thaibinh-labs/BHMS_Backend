namespace BHMS_Backend.Application.Common.Interfaces;

/// <summary>
/// Opt-in contract for a server-issued, non-sensitive workflow identifier that is safe to place in
/// logs and traces. Never populate this value from credentials, tenant identity, contact data,
/// addresses, attachments, payment proof, or other user-provided sensitive values.
/// </summary>
public interface IWorkflowRequest
{
    string WorkflowId { get; }
}
