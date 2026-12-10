using BHMS_Backend.Application.Reports.Search;
using BHMS_Backend.Application.Reports.Search.Queries.Search;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Reports;

public sealed class SearchTermTests
{
    private static readonly SearchQueryValidator s_validator = new();

    [TestCase("ab")]
    [TestCase("  r101  ")]
    [TestCase("Nguyễn")]
    public void A_term_of_two_to_one_hundred_characters_is_valid(string term) =>
        SearchTerm.IsValidLength(term).ShouldBeTrue();

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    [TestCase("a")]
    [TestCase(" a ")]
    [TestCase("line\nbreak")]
    public void A_missing_short_or_control_term_is_invalid(string? term) =>
        SearchTerm.IsValidLength(term).ShouldBeFalse();

    [Test]
    public void A_term_over_the_limit_is_invalid() =>
        SearchTerm.IsValidLength(new string('a', SearchLimits.MaxTermLength + 1)).ShouldBeFalse();

    [Test]
    public void Codes_ignore_case_and_whitespace_runs_without_dropping_characters()
    {
        var term = SearchTerm.Parse("  hd-bp1 \t 0001 ");

        term.Code.ShouldBe("HD-BP1 0001");
    }

    [Test]
    public void Names_ignore_accents_case_and_the_d_stroke()
    {
        SearchTerm.Parse("  nguyễn  ĐỨC ").Name.ShouldBe("NGUYEN DUC");
    }

    [TestCase("0901 234 567", "0901234567")]
    [TestCase("+84 (901) 234-567", "+84901234567")]
    [TestCase("234", "234")]
    public void A_phone_shaped_term_with_enough_digits_also_searches_phones(
        string term,
        string expected
    ) => SearchTerm.Parse(term).Phone.ShouldBe(expected);

    [TestCase("12")]
    [TestCase("R101")]
    [TestCase("Nguyễn 0901")]
    public void Other_terms_never_search_phones(string term) =>
        SearchTerm.Parse(term).Phone.ShouldBeNull();

    [Test]
    public void A_document_number_is_trimmed_and_upper_cased_keeping_zeros()
    {
        SearchTerm.Parse(" 0790a99000123 ").DocumentNumber.ShouldBe("0790A99000123");
    }

    [TestCase("0901234567", "0901234567", true, "0901234567")]
    [TestCase("0901234567", "0901234567", false, "*******567")]
    [TestCase("+84 901 234 567", "+84901234567", false, "*********567")]
    [TestCase("12", "12", false, "12")]
    public void A_phone_is_whole_only_when_the_reader_may_see_it(
        string phone,
        string normalized,
        bool full,
        string expected
    ) => SearchSources.PhoneForReader(phone, normalized, full).ShouldBe(expected);

    [Test]
    public void A_missing_phone_stays_missing() =>
        SearchSources.PhoneForReader(null, null, false).ShouldBeNull();

    [Test]
    public void A_query_with_unknown_repeated_or_empty_kinds_is_rejected()
    {
        s_validator.Validate(new SearchQuery("r101", ["lease"])).IsValid.ShouldBeFalse();
        s_validator.Validate(new SearchQuery("r101", ["room", "room"])).IsValid.ShouldBeFalse();
        s_validator.Validate(new SearchQuery("r101", [])).IsValid.ShouldBeFalse();
        s_validator.Validate(new SearchQuery("r101", ["room", "debt"])).IsValid.ShouldBeTrue();
    }

    [Test]
    public void Page_size_and_debt_state_are_bounded()
    {
        s_validator.Validate(new SearchQuery("r101", PageSize: 0)).IsValid.ShouldBeFalse();
        s_validator
            .Validate(new SearchQuery("r101", PageSize: SearchLimits.MaxPageSize + 1))
            .IsValid.ShouldBeFalse();
        s_validator
            .Validate(new SearchQuery("r101", PageSize: SearchLimits.MaxPageSize))
            .IsValid.ShouldBeTrue();
        s_validator.Validate(new SearchQuery("r101", DebtState: "paid")).IsValid.ShouldBeFalse();
        s_validator
            .Validate(new SearchQuery("r101", DebtState: "partially_paid"))
            .IsValid.ShouldBeTrue();
    }

    [Test]
    public void A_term_error_is_reported_on_the_term_field()
    {
        var result = s_validator.Validate(new SearchQuery("x"));

        result.Errors.Select(error => error.PropertyName).ShouldBe(["Term"]);
    }
}
