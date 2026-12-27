namespace KiteKey.EntityFrameworkCore;

/// <summary>Supplies the verified <see cref="ContextMetadata"/> for one dependency injection scope (a request or a job).</summary>
public interface IContextMetadataFactory
{
    /// <summary>
    /// Called once per scope, when the scoped metadata is first resolved. Throw when no verified customer
    /// is available instead of returning a value that matches nothing or everything.
    /// </summary>
    ContextMetadata Create();
}
