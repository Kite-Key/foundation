namespace KiteKey.EntityFrameworkCore;

public interface IRecord
{
    Guid Id { get; }
}

/// <summary>Marks an entity hierarchy owned by a single customer.</summary>
public interface ICustomerRecord : IRecord
{
    Guid CustomerId { get; set; }
}

/// <summary>Opt in to automatic UTC creation and modification times on tracked saves.</summary>
public interface IChangeTracked
{
    DateTime DatabaseCreationTimestamp { get; set; }
    DateTime DatabaseModificationTimestamp { get; set; }
}
