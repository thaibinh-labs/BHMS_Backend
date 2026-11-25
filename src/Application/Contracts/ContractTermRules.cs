using System.Linq.Expressions;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Contracts.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Contracts;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Contracts;

/// <summary>The rules on the terms that Create and Update share, so the two never drift apart.</summary>
internal static class ContractTermRules
{
    internal static void Apply<TCommand>(
        AbstractValidator<TCommand> validator,
        Expression<Func<TCommand, long?>> rentAmount,
        Expression<Func<TCommand, int?>> billingDay,
        Expression<Func<TCommand, string?>> chargeStartBasis,
        Expression<Func<TCommand, long?>> agreedDepositAmount,
        Expression<Func<TCommand, string?>> textTerms,
        Expression<Func<TCommand, string?>> note
    )
    {
        validator
            .RuleFor(rentAmount)
            .Must(value => value is null || value >= Money.MinimumAmount)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, Money.MinimumAmount));
        validator
            .RuleFor(agreedDepositAmount)
            .Must(value => value is null || value >= Money.MinimumAmount)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, Money.MinimumAmount));
        validator
            .RuleFor(billingDay)
            .Must(ContractTerms.IsValidBillingDay)
            .WithMessage(_ =>
                MessageText.Format(
                    CommonMessages.InclusiveRange,
                    ContractTerms.MinimumBillingDay,
                    ContractTerms.MaximumBillingDay
                )
            );
        validator
            .RuleFor(chargeStartBasis)
            .Must(value => value is null || ChargeStartBasis.IsValid(value))
            .WithMessage(_ => ContractMessages.ChargeStartBasisInvalid);
        validator
            .RuleFor(textTerms)
            .Must(value => TextRules.FitsAfterTrimming(value, ContractTerms.TextTermsMaxLength))
            .WithMessage(_ =>
                MessageText.Format(CommonMessages.TextTooLong, ContractTerms.TextTermsMaxLength)
            );
        validator
            .RuleFor(note)
            .Must(value => TextRules.FitsAfterTrimming(value, ContractTerms.NoteMaxLength))
            .WithMessage(_ =>
                MessageText.Format(CommonMessages.TextTooLong, ContractTerms.NoteMaxLength)
            );
    }
}
