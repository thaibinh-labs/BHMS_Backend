using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Payments;

public static class PaymentSequences
{
    public static readonly PropertySequence Payment = new(ResourceNames.Payment);
}
