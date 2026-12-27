namespace KiteKey.EntityFrameworkCore;

/// <summary>
/// Trusted identity for one request or background job, fixed for the context lifetime.
/// Applications may derive from this record to carry extra immutable values such as an active
/// membership; the base type always names exactly one customer and there is no unscoped value.
/// </summary>
public record ContextMetadata
{
    public ContextMetadata(Guid customerId, string? userId = null)
    {
        if (customerId == Guid.Empty)
            throw new ArgumentException("A customer is required.", nameof(customerId));

        CustomerId = customerId;
        UserId = userId;
    }

    public Guid CustomerId { get; }
    public string? UserId { get; }
}
