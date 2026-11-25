using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Contracts;

public static class ContractSequences
{
    public static readonly PropertySequence Contract = new(ResourceNames.Contract);
}
