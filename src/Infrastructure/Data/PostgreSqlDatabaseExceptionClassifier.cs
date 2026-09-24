using BHMS_Backend.Application.Common.Interfaces;
using Npgsql;

namespace BHMS_Backend.Infrastructure.Data;

internal sealed class PostgreSqlDatabaseExceptionClassifier : IDatabaseExceptionClassifier
{
    public bool IsUniqueConstraintViolation(Exception exception, string constraintName)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentException.ThrowIfNullOrWhiteSpace(constraintName);

        return exception is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                ConstraintName: var actualConstraint,
            }
            && string.Equals(actualConstraint, constraintName, StringComparison.Ordinal)
            || exception.InnerException is not null
            && IsUniqueConstraintViolation(exception.InnerException, constraintName);
    }
}
