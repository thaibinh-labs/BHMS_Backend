using BHMS_Backend.Application.Common.Messages;

namespace BHMS_Backend.Application.Common.Pagination;

public sealed class PageRequestValidator<T> : AbstractValidator<T>
    where T : IPagedRequest
{
    public PageRequestValidator()
    {
        RuleFor(request => request.Page)
            .GreaterThanOrEqualTo(1)
            .WithMessage(_ => MessageText.Format(CommonMessages.MinimumValue, 1));
        RuleFor(request => request.PageSize)
            .InclusiveBetween(1, PaginationDefaults.MaxPageSize)
            .WithMessage(_ =>
                MessageText.Format(CommonMessages.InclusiveRange, 1, PaginationDefaults.MaxPageSize)
            );
        RuleFor(request => request.Page)
            .Must((request, page) => ((long)page - 1) * request.PageSize <= int.MaxValue)
            .When(request =>
                request.Page >= 1 && request.PageSize is >= 1 and <= PaginationDefaults.MaxPageSize
            )
            .WithMessage(_ => CommonMessages.PageOffsetOutOfRange);
    }
}
