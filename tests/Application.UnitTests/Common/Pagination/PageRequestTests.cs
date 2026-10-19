using AutoMapper;
using BHMS_Backend.Application.Common.Pagination;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Application.Properties.Hierarchy.Buildings.Queries.GetBuildings;
using BHMS_Backend.Application.Properties.Hierarchy.Floors.Queries.GetFloors;
using BHMS_Backend.Application.Properties.Queries.GetProperties;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Common.Pagination;

public sealed class PageRequestTests
{
    private readonly MapperConfiguration _mappingConfiguration = new(
        _ => { },
        NullLoggerFactory.Instance
    );

    [TestCase(1, 1)]
    [TestCase(1, 100)]
    [TestCase(int.MaxValue, 1)]
    [TestCase(1073741824, 2)]
    [TestCase(21474837, 100)]
    public void ValidatorShouldAcceptRepresentableOffsets(int page, int pageSize)
    {
        var result = new PageRequestValidator<PageRequest>().Validate(
            new PageRequest(page, pageSize)
        );

        result.IsValid.ShouldBeTrue();
    }

    [TestCase(0, 20, "Page")]
    [TestCase(-1, 20, "Page")]
    [TestCase(int.MinValue, 20, "Page")]
    [TestCase(1, 0, "PageSize")]
    [TestCase(1, -1, "PageSize")]
    [TestCase(1, 101, "PageSize")]
    [TestCase(1, int.MaxValue, "PageSize")]
    [TestCase(int.MaxValue, 2, "Page")]
    [TestCase(1073741825, 2, "Page")]
    [TestCase(21474838, 100, "Page")]
    public async Task InvalidPagingShouldFailBeforeQueryExecution(
        int page,
        int pageSize,
        string field
    )
    {
        // This provider cannot execute EF async reads: validation must fail before reaching it.
        var query = new[] { 1 }.AsQueryable().OrderBy(value => value);

        var exception = await query.ToPagedResultAsync(
            new PageRequest(page, pageSize),
            value => value
        );

        exception.IsFailure.ShouldBeTrue();
        exception.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        exception.Error.FieldErrors.Keys.ShouldBe([field]);

        var projectedException = await query.ToPagedResultAsync<int, int>(
            new PageRequest(page, pageSize),
            _mappingConfiguration
        );

        projectedException.IsFailure.ShouldBeTrue();
        projectedException.Error.FieldErrors.Keys.ShouldBe([field]);
    }

    [TestCase(0, 20)]
    [TestCase(1, 0)]
    [TestCase(1, 101)]
    [TestCase(int.MaxValue, 2)]
    [TestCase(1073741824, 2)]
    [TestCase(21474837, 100)]
    public void ListValidatorsShouldComposeTheSharedRules(int page, int pageSize)
    {
        var expected = new PageRequestValidator<PageRequest>()
            .Validate(new PageRequest(page, pageSize))
            .Errors.Select(error => error.PropertyName)
            .ToArray();
        var property = new GetPropertiesQueryValidator().Validate(
            new GetPropertiesQuery { Page = page, PageSize = pageSize }
        );
        var building = new GetBuildingsQueryValidator().Validate(
            new GetBuildingsQuery(Guid.NewGuid()) { Page = page, PageSize = pageSize }
        );
        var floor = new GetFloorsQueryValidator().Validate(
            new GetFloorsQuery(Guid.NewGuid(), Guid.NewGuid()) { Page = page, PageSize = pageSize }
        );

        property.Errors.Select(error => error.PropertyName).ShouldBe(expected);
        building.Errors.Select(error => error.PropertyName).ShouldBe(expected);
        floor.Errors.Select(error => error.PropertyName).ShouldBe(expected);
    }

    [Test]
    public void PagedQueriesShouldInheritTheDefaultPagingValues()
    {
        IPagedRequest[] requests =
        [
            new GetPropertiesQuery(),
            new GetBuildingsQuery(Guid.NewGuid()),
            new GetFloorsQuery(Guid.NewGuid(), Guid.NewGuid()),
        ];

        foreach (var request in requests)
        {
            request.Page.ShouldBe(1);
            request.PageSize.ShouldBe(20);
        }
    }

    [TestCase(1, 1000, "PageSize")]
    [TestCase(0, 20, "Page")]
    [TestCase(int.MaxValue, 100, "Page")]
    public async Task HelperShouldRejectQueryCopiesModifiedAfterValidation(
        int page,
        int pageSize,
        string field
    )
    {
        var original = new GetPropertiesQuery();
        new GetPropertiesQueryValidator().Validate(original).IsValid.ShouldBeTrue();
        var modified = original with { Page = page, PageSize = pageSize };
        var query = new[] { 1 }.AsQueryable().OrderBy(value => value);

        var exception = await query.ToPagedResultAsync(modified, value => value);

        exception.IsFailure.ShouldBeTrue();
        exception.Error.Kind.ShouldBe(ApplicationErrorKind.Validation);
        exception.Error.FieldErrors.Keys.ShouldBe([field]);
        original.Page.ShouldBe(1);
        original.PageSize.ShouldBe(20);

        var projectedException = await query.ToPagedResultAsync<int, int>(
            modified,
            _mappingConfiguration
        );

        projectedException.IsFailure.ShouldBeTrue();
        projectedException.Error.FieldErrors.Keys.ShouldBe([field]);
    }

    [Test]
    public async Task HelperShouldHonorCancellationBeforeReading()
    {
        var query = new[] { 1 }.AsQueryable().OrderBy(value => value);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() =>
            query.ToPagedResultAsync(new PageRequest(), value => value, cancellation.Token)
        );

        await Should.ThrowAsync<OperationCanceledException>(() =>
            query.ToPagedResultAsync<int, int>(
                new PageRequest(),
                _mappingConfiguration,
                cancellation.Token
            )
        );
    }
}
