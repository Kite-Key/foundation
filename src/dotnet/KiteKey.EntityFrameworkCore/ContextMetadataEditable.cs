namespace KiteKey.EntityFrameworkCore;

/// <summary>
/// Metadata assigned by hand for background jobs, migrations, design-time tooling and tests.
/// Assign <see cref="Value"/> right after creating the scope and before resolving anything that depends on
/// <see cref="ContextMetadata"/>. The value is fixed once <see cref="Create"/> has returned it, because a
/// context already built from it cannot observe a later change. There is no default: an unassigned
/// value throws instead of producing an unfiltered context.
/// </summary>
public sealed class ContextMetadataEditable : IContextMetadataFactory
{
    private readonly object _gate = new();
    private ContextMetadata? _value;
    private bool _used;

    /// <summary>The metadata for this scope. Assignable until the first <see cref="Create"/> call.</summary>
    public ContextMetadata Value
    {
        get
        {
            lock (_gate)
                return _value ?? throw Unassigned();
        }
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            lock (_gate)
            {
                if (_used)
                    throw new InvalidOperationException("The metadata was already used to create this scope's services; create a new scope for another customer.");

                _value = value;
            }
        }
    }

    /// <inheritdoc />
    public ContextMetadata Create()
    {
        lock (_gate)
        {
            var value = _value ?? throw Unassigned();
            _used = true;
            return value;
        }
    }

    private static InvalidOperationException Unassigned() =>
        new($"No {nameof(ContextMetadata)} was assigned to this scope; set {nameof(Value)} before resolving customer-scoped services.");
}
