using BHMS_Backend.Application.Common.Persistence;
using BHMS_Backend.Application.Common.Results;

namespace BHMS_Backend.Application.Invoices;

public static class InvoiceSequences
{
    public static readonly PropertySequence Invoice = new(ResourceNames.Invoice);
}
