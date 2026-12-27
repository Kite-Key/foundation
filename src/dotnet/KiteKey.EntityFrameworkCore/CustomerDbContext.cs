using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace KiteKey.EntityFrameworkCore;

/// <summary>Applies customer isolation to ICustomerRecord entities and timestamps tracked saves.</summary>
public abstract class CustomerDbContext : DbContext
{
    private readonly TimeProvider _clock;

    protected CustomerDbContext(DbContextOptions options, ContextMetadata metadata, TimeProvider? clock = null)
        : base(options)
    {
        ContextMetadata = metadata ?? throw new ArgumentNullException(nameof(metadata));
        _clock = clock ?? TimeProvider.System;
    }

    public ContextMetadata ContextMetadata { get; }

    /// <summary>Configure application entities and relationships before customer conventions are applied.</summary>
    protected virtual void ConfigureModel(ModelBuilder builder) { }

    protected sealed override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        ConfigureModel(modelBuilder);

        // Keep the context access in the expression so the cached model uses the querying customer.
        Expression<Func<Guid>> currentCustomer = () => ContextMetadata.CustomerId;
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            if (!typeof(ICustomerRecord).IsAssignableFrom(entity.ClrType))
            {
                if (entity.FindProperty(nameof(ICustomerRecord.CustomerId)) != null)
                    throw new InvalidOperationException($"{entity.Name} maps CustomerId but does not implement ICustomerRecord.");
                continue;
            }

            ValidateCustomerMapping(entity);
            if (entity.BaseType != null)
                continue;

            var builder = modelBuilder.Entity(entity.ClrType);
            var row = Expression.Parameter(entity.ClrType, "row");
            var customer = Expression.Property(row, nameof(ICustomerRecord.CustomerId));
            builder.HasQueryFilter("KiteKey.Customer", Expression.Lambda(Expression.Equal(customer, currentCustomer.Body), row));

            // Query filters do not participate in UPDATE/DELETE generated for detached records.
            builder.Property<Guid>(nameof(ICustomerRecord.CustomerId))
                .IsConcurrencyToken()
                .ValueGeneratedOnAdd()
                .HasValueGenerator<CustomerIdGenerator>();
        }
    }

    private static void ValidateCustomerMapping(IReadOnlyEntityType entity)
    {
        if (entity.IsOwned() || !typeof(ICustomerRecord).IsAssignableFrom(entity.GetRootType().ClrType))
            throw new InvalidOperationException($"Mark the non-owned root of {entity.Name} as an ICustomerRecord.");

        foreach (var key in entity.GetDeclaredForeignKeys())
        {
            if (!typeof(ICustomerRecord).IsAssignableFrom(key.PrincipalEntityType.ClrType))
                continue;

            var pairs = key.Properties.Zip(key.PrincipalKey.Properties);
            if (!pairs.Any(pair => pair.First.Name == nameof(ICustomerRecord.CustomerId)
                && pair.Second.Name == nameof(ICustomerRecord.CustomerId)))
                throw new InvalidOperationException($"The relationship from {entity.Name} to {key.PrincipalEntityType.Name} must pair both CustomerId properties.");
        }
    }

    public sealed override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        PrepareChanges();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public sealed override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        PrepareChanges();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void PrepareChanges()
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
                continue;

            if (entry.Entity is ICustomerRecord)
            {
                var owner = entry.Property(nameof(ICustomerRecord.CustomerId));
                if (!ContextMetadata.CustomerId.Equals(owner.CurrentValue)
                    || (entry.State != EntityState.Added && !ContextMetadata.CustomerId.Equals(owner.OriginalValue)))
                    throw new InvalidOperationException("A record must belong to the current customer and cannot change owners.");

                if (entry.State == EntityState.Modified)
                    owner.IsModified = false;
            }

            if (entry.Entity is IChangeTracked && entry.State is EntityState.Added or EntityState.Modified)
            {
                var created = entry.Property(nameof(IChangeTracked.DatabaseCreationTimestamp));
                if (entry.State == EntityState.Added)
                    created.CurrentValue = now;
                else
                    created.IsModified = false;

                entry.Property(nameof(IChangeTracked.DatabaseModificationTimestamp)).CurrentValue = now;
            }
        }
    }

    private sealed class CustomerIdGenerator : ValueGenerator<Guid>
    {
        public override bool GeneratesTemporaryValues => false;

        public override Guid Next(EntityEntry entry) => ((CustomerDbContext)entry.Context).ContextMetadata.CustomerId;
    }
}
