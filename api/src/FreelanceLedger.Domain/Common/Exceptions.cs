namespace FreelanceLedger.Domain.Common;

/// <summary>A business rule was broken. The message is safe to show to the user.</summary>
public class DomainException(string message) : Exception(message);

public sealed class NotFoundException(string what) : Exception($"{what} was not found.");

public sealed class TooManyRequestsException(string message) : Exception(message);
