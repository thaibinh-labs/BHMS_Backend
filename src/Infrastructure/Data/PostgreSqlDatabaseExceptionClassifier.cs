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

    public bool IsDeadlock(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception is PostgresException
        {
            SqlState: PostgresErrorCodes.DeadlockDetected
        }
        || exception.InnerException is not null
        && IsDeadlock(exception.InnerException);
    }

    public bool IsSerializationFailure(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception is PostgresException
        {
            SqlState: PostgresErrorCodes.SerializationFailure
        }
        || exception.InnerException is not null
        && IsSerializationFailure(exception.InnerException);
    }
}
