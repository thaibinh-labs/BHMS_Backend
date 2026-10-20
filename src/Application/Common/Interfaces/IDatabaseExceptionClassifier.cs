namespace BHMS_Backend.Application.Common.Interfaces;

public interface IDatabaseExceptionClassifier
{
    bool IsOptimisticConcurrency(Exception exception);

    bool IsUniqueConstraintViolation(Exception exception, string constraintName);

    bool IsDeadlock(Exception exception);

    bool IsSerializationFailure(Exception exception);
}
