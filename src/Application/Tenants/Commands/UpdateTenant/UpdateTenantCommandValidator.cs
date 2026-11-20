using System.Linq.Expressions;
using BHMS_Backend.Application.Common.Messages;
using BHMS_Backend.Application.Common.Validation;
using BHMS_Backend.Application.Tenants.Messages;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Domain.Tenants;

namespace BHMS_Backend.Application.Tenants.Commands.UpdateTenant;

public sealed class UpdateTenantCommandValidator : AbstractValidator<UpdateTenantCommand>
{
    public UpdateTenantCommandValidator(TimeProvider timeProvider)
    {
        DateOnly Today() => BusinessCalendar.Today(timeProvider.GetUtcNow());

        RuleFor(command => command.PropertyId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.TenantId)
            .NotEmpty()
            .WithMessage(_ => CommonMessages.IdentifierInvalid);
        RuleFor(command => command.Version)
            .GreaterThan(0u)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(command => command.Reason)
            .Must(value => BusinessReasonRules.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.FullName)
            .Must(value => !string.IsNullOrWhiteSpace(value))
            .WithMessage(_ => CommonMessages.ValueRequired)
            .Must(value => Fits(value, Tenant.FullNameMaxLength))
            .WithMessage(_ => TextTooLong(Tenant.FullNameMaxLength))
            .Must(value => TenantText.IsOptional(value, int.MaxValue))
            .WithMessage(_ => TenantMessages.LineBreaksNotAllowed);
        RuleFor(command => command.Phone)
            .Must(value => IsOptionalPhone(value))
            .WithMessage(_ => TenantMessages.PhoneInvalid);
        RuleFor(command => command.Email)
            .Must(value => IsOptionalEmail(value))
            .WithMessage(_ => TenantMessages.EmailInvalid);
        RuleFor(command => command.Gender)
            .Must(value => value is null || TenantGender.IsValid(value))
            .WithMessage(_ => CommonMessages.ValueInvalid);
        RuleFor(command => command.DateOfBirth)
            .Must(value => Tenant.IsValidDate(value, Today()))
            .WithMessage(_ => TenantMessages.DateAfterToday);
        Text(command => command.PermanentAddress, Tenant.PermanentAddressMaxLength, true);
        Text(command => command.Occupation, Tenant.OccupationMaxLength);
        Text(command => command.WorkplaceOrSchool, Tenant.WorkplaceOrSchoolMaxLength);
        Text(command => command.Note, Tenant.NoteMaxLength, true);
        RuleFor(command => command.EmergencyContact)
            .ChildRules(contact =>
            {
                contact
                    .RuleFor(value => value!.Name)
                    .Must(value => !string.IsNullOrWhiteSpace(value))
                    .WithMessage(_ => CommonMessages.ValueRequired)
                    .Must(value => Fits(value, EmergencyContact.NameMaxLength))
                    .WithMessage(_ => TextTooLong(EmergencyContact.NameMaxLength))
                    .Must(value => TenantText.IsOptional(value, int.MaxValue))
                    .WithMessage(_ => TenantMessages.LineBreaksNotAllowed);
                contact
                    .RuleFor(value => value!.Relationship)
                    .Must(value => Fits(value, EmergencyContact.RelationshipMaxLength))
                    .WithMessage(_ => TextTooLong(EmergencyContact.RelationshipMaxLength))
                    .Must(value => TenantText.IsOptional(value, int.MaxValue))
                    .WithMessage(_ => TenantMessages.LineBreaksNotAllowed);
                contact
                    .RuleFor(value => value!.Phone)
                    .Must(value => IsOptionalPhone(value))
                    .WithMessage(_ => TenantMessages.PhoneInvalid)
                    .Must(
                        (value, phone) =>
                            TenantText.Optional(phone) is not null
                            || TenantText.Optional(value!.Email) is not null
                    )
                    .WithMessage(_ => TenantMessages.ContactMethodRequired);
                contact
                    .RuleFor(value => value!.Email)
                    .Must(value => IsOptionalEmail(value))
                    .WithMessage(_ => TenantMessages.EmailInvalid);
            })
            .When(command => command.EmergencyContact is not null);
        RuleFor(command => command.IdentityDocument)
            .ChildRules(document =>
            {
                document
                    .RuleFor(value => value!.Type)
                    .Must(value => IdentityDocumentType.IsValid(value))
                    .WithMessage(_ => CommonMessages.ValueInvalid);
                document
                    .RuleFor(value => value!.Number)
                    .Must(value => !string.IsNullOrWhiteSpace(value))
                    .WithMessage(_ => CommonMessages.ValueRequired)
                    .Must(value => Fits(value, IdentityDocument.NumberMaxLength))
                    .WithMessage(_ => TextTooLong(IdentityDocument.NumberMaxLength))
                    .Must(value => TenantText.IsOptional(value, int.MaxValue))
                    .WithMessage(_ => TenantMessages.LineBreaksNotAllowed);
                document
                    .RuleFor(value => value!.IssuePlace)
                    .Must(value => Fits(value, IdentityDocument.IssuePlaceMaxLength))
                    .WithMessage(_ => TextTooLong(IdentityDocument.IssuePlaceMaxLength))
                    .Must(value => TenantText.IsOptional(value, int.MaxValue))
                    .WithMessage(_ => TenantMessages.LineBreaksNotAllowed);
                document
                    .RuleFor(value => value!.IssueDate)
                    .Must(value => Tenant.IsValidDate(value, Today()))
                    .WithMessage(_ => TenantMessages.DateAfterToday);
            })
            .When(command => command.IdentityDocument is not null);
        RuleFor(command => command.IdentityDocument!.IssueDate)
            .Must((command, issueDate) => Tenant.IsValidIssueDate(issueDate, command.DateOfBirth))
            .WithMessage(_ => TenantMessages.IssueDateBeforeBirth)
            .When(command => command.IdentityDocument is not null);
    }

    private void Text(
        Expression<Func<UpdateTenantCommand, string?>> field,
        int maxLength,
        bool allowNewlines = false
    ) =>
        RuleFor(field)
            .Must(value => Fits(value, maxLength))
            .WithMessage(_ => TextTooLong(maxLength))
            .Must(value => TenantText.IsOptional(value, int.MaxValue, allowNewlines))
            .WithMessage(_ => TenantMessages.LineBreaksNotAllowed);

    private static bool Fits(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().EnumerateRunes().Count() <= maxLength;

    private static string TextTooLong(int maxLength) =>
        MessageText.Format(CommonMessages.TextTooLong, maxLength);

    private static bool IsOptionalPhone(string? value) =>
        TenantText.Optional(value) is null || TenantText.IsValidPhone(value, Tenant.PhoneMaxLength);

    private static bool IsOptionalEmail(string? value) =>
        TenantText.Optional(value) is null || TenantText.IsValidEmail(value, Tenant.EmailMaxLength);
}
