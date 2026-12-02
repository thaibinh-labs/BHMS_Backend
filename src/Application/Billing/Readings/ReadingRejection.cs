namespace BHMS_Backend.Application.Billing.Readings;

/// <summary>Why one row of a bulk request was not saved; stable for the client.</summary>
public static class ReadingRejection
{
    public const string MeterNotFound = "meter_not_found";
    public const string MeterNotActive = "meter_not_active";
    public const string MeterNotInPeriod = "meter_not_in_period";
    public const string RepeatedInRequest = "repeated_in_request";
    public const string AlreadyRecorded = "already_recorded";
    public const string DateInvalid = "date_invalid";
    public const string ValueInvalid = "value_invalid";
}
