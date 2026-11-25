namespace BHMS_Backend.Domain.Common;

/// <summary>An entity whose writes are checked against the version the client last saw.</summary>
public interface IVersioned
{
    uint Version { get; }
}
