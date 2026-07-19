// ABOUTME: Represents a transaction whose commit acknowledgement could not be confirmed.
// ABOUTME: Prevents callers and provider execution strategies from replaying possibly committed work.

namespace Event.ControlPlane.Application.Persistence;

public sealed class TransactionCommitUnknownException(Exception innerException)
    : Exception("The transaction commit result is unknown.", innerException);
