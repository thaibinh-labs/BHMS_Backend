namespace BHMS_Backend.Application.Common.Persistence;

/// <summary>
/// A counter that runs separately inside each Property, for one kind of resource. The resource
/// name is stored with the count, so it must never change once a counter is in use.
/// </summary>
public sealed record PropertySequence(string Resource);
