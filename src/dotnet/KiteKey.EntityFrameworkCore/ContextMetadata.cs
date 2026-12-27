namespace KiteKey.EntityFrameworkCore;

/// <summary>Trusted identity for one request or background job, fixed for the context lifetime.</summary>
public sealed record ContextMetadata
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
