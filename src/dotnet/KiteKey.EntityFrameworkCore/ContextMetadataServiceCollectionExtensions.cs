using Microsoft.Extensions.DependencyInjection;

namespace KiteKey.EntityFrameworkCore;

/// <summary>Registers the scoped <see cref="ContextMetadata"/> that customer contexts are built from.</summary>
public static class ContextMetadataServiceCollectionExtensions
{
    /// <summary>
    /// Register <typeparamref name="TFactory"/>, <see cref="IContextMetadataFactory"/> and a scoped
    /// <see cref="ContextMetadata"/> created by the factory the first time it is resolved in a scope.
    /// The last registration wins, so a test host can replace a request factory.
    /// </summary>
    public static IServiceCollection AddContextMetadata<TFactory>(this IServiceCollection services)
        where TFactory : class, IContextMetadataFactory
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<TFactory>();
        services.AddScoped<IContextMetadataFactory>(provider => provider.GetRequiredService<TFactory>());
        services.AddScoped(provider => provider.GetRequiredService<IContextMetadataFactory>().Create());
        return services;
    }

    /// <summary>
    /// As <see cref="AddContextMetadata{TFactory}"/>, and also resolve the same scoped instance as the
    /// application's derived <typeparamref name="TMetadata"/>. Resolving it fails when the factory created another type.
    /// </summary>
    public static IServiceCollection AddContextMetadata<TFactory, TMetadata>(this IServiceCollection services)
        where TFactory : class, IContextMetadataFactory
        where TMetadata : ContextMetadata
    {
        services.AddContextMetadata<TFactory>();
        services.AddScoped(provider =>
        {
            var metadata = provider.GetRequiredService<ContextMetadata>();
            return metadata as TMetadata
                ?? throw new InvalidOperationException($"{typeof(TFactory).Name} created {metadata.GetType().Name}, not {typeof(TMetadata).Name}.");
        });
        return services;
    }
}
