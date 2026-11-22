namespace BHMS_Backend.Domain.Contracts;

public static class ContractMemberRole
{
    public const string PrimaryContractHolder = "primary_contract_holder";
    public const string CoTenant = "co_tenant";

    public static IReadOnlyList<string> All { get; } = [PrimaryContractHolder, CoTenant];

    public static bool IsValid(string? value) => value is PrimaryContractHolder or CoTenant;
}

/// <summary>A Tenant's role on a Contract. Exactly one member is the primary holder.</summary>
public sealed class ContractMember : BaseEntity
{
    private ContractMember() { }

    public Guid ContractId { get; private set; }
    public Guid TenantId { get; private set; }
    public string Role { get; private set; } = string.Empty;

    public bool IsPrimary => Role == ContractMemberRole.PrimaryContractHolder;

    internal void ChangeRole(string role)
    {
        if (!ContractMemberRole.IsValid(role))
        {
            throw new ArgumentException("A valid member role is required.", nameof(role));
        }
        Role = role;
    }

    internal static ContractMember Create(Guid contractId, Guid tenantId, string role)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("A Tenant is required.", nameof(tenantId));
        }
        if (!ContractMemberRole.IsValid(role))
        {
            throw new ArgumentException("A valid member role is required.", nameof(role));
        }
        return new ContractMember
        {
            ContractId = contractId,
            TenantId = tenantId,
            Role = role,
        };
    }
}
