namespace BHMS_Backend.Domain.Properties;

public sealed class BusinessCode : ValueObject
{
    public const int MaxLength = 32;

    private BusinessCode() { }

    private BusinessCode(string value)
    {
        Value = value;
        NormalizedValue = value.ToUpperInvariant();
    }

    public string Value { get; private set; } = string.Empty;

    public string NormalizedValue { get; private set; } = string.Empty;

    public static BusinessCode Create(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("A business code is required.", nameof(value));
        }

        var trimmed = value.Trim();
        if (trimmed.Length > MaxLength)
        {
            throw new ArgumentException(
                $"A business code cannot exceed {MaxLength} characters.",
                nameof(value)
            );
        }

        if (trimmed.Any(char.IsControl))
        {
            throw new ArgumentException(
                "A business code cannot contain control characters.",
                nameof(value)
            );
        }

        return new BusinessCode(trimmed);
    }

    public override string ToString() => Value;

    protected override IEnumerable<object> GetEqualityComponents()
    {
        yield return NormalizedValue;
    }
}
