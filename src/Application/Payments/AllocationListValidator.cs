using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Payments;

internal sealed class AllocationListValidator : AbstractValidator<IReadOnlyList<AllocationInput>>
{
    private const int MaxItems = 100;

    public AllocationListValidator()
    {
        RuleFor(list => list.Count)
            .LessThanOrEqualTo(MaxItems)
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleForEach(list => list)
            .ChildRules(item =>
            {
                item.RuleFor(allocation => allocation.InvoiceId)
                    .NotEmpty()
                    .WithMessage(_ => CommonMessages.IdentifierInvalid);
                item.RuleFor(allocation => allocation.Amount)
                    .GreaterThan(0)
                    .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
            });
    }
}
