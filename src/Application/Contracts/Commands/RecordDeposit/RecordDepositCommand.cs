using BHMS_Backend.Application.Common.Auditing;
using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Common.Security;
using BHMS_Backend.Application.Contracts.Auditing;

namespace BHMS_Backend.Application.Contracts.Commands.RecordDeposit;

/// <summary>
/// Records the deposit actually collected for a draft or pending Contract. The amount must equal
/// the agreed deposit. A Cashier can do this; it is not a Payment and sits outside Debt.
/// </summary>
[Authorize(Capabilities.DepositRecord, AuthorizationScope.Property)]
public sealed record RecordDepositCommand(
    Guid PropertyId,
    Guid ContractId,
    long Amount,
    DateOnly CollectedOn,
    string Method,
    string? Reference
) : IRequest<Result<DepositRecordedDto>>, IPropertyRequest, IAuditedRequest, ITransactionalRequest
{
    public AuditOperationDefinition AuditOperation => ContractAuditDefinitions.RecordDeposit;
    public Guid? AuditResourceId => ContractId;
    public Guid? AuditPropertyId => PropertyId;
    public string? AuditWorkflowReference => null;

    public IReadOnlyDictionary<string, Func<ApplicationError>> UniqueConstraints =>
        new Dictionary<string, Func<ApplicationError>>
        {
            [ContractConstraintNames.DepositOnePerContract] = ContractErrors.DepositExists,
        };
}
