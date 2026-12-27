using KiteKey.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KiteKey.Tests;

public sealed class ContextMetadataFactoryTests
{
    private sealed record JobMetadata : ContextMetadata
    {
        public JobMetadata(Guid customerId, string jobId) : base(customerId) => JobId = jobId;

        public string JobId { get; }
    }

    private sealed class FixedFactory : IContextMetadataFactory
    {
        public static readonly ContextMetadata Value = new(Guid.NewGuid());

        public ContextMetadata Create() => Value;
    }

    private static ServiceProvider Build(Action<IServiceCollection> register)
    {
        var services = new ServiceCollection();
        register(services);
        return services.BuildServiceProvider(validateScopes: true);
    }

    [Fact]
    public void UnassignedEditableFailsClosed()
    {
        var editable = new ContextMetadataEditable();
        Assert.Throws<InvalidOperationException>(() => editable.Create());
        Assert.Throws<InvalidOperationException>(() => editable.Value);
        Assert.Throws<ArgumentNullException>(() => editable.Value = null!);
    }

    [Fact]
    public void EditableCanBeReassignedUntilFirstUseThenIsFixed()
    {
        var editable = new ContextMetadataEditable { Value = new ContextMetadata(Guid.NewGuid()) };
        var chosen = new ContextMetadata(Guid.NewGuid());
        editable.Value = chosen;

        Assert.Same(chosen, editable.Create());
        Assert.Same(chosen, editable.Create());
        Assert.Throws<InvalidOperationException>(() => editable.Value = new ContextMetadata(Guid.NewGuid()));
        Assert.Same(chosen, editable.Value);
    }

    [Fact]
    public void EachScopeResolvesItsOwnMetadataFromTheSameFactoryInstance()
    {
        using var provider = Build(services => services.AddContextMetadata<ContextMetadataEditable>());
        var first = new ContextMetadata(Guid.NewGuid());
        var second = new ContextMetadata(Guid.NewGuid());
        using var a = provider.CreateScope();
        using var b = provider.CreateScope();
        a.ServiceProvider.GetRequiredService<ContextMetadataEditable>().Value = first;
        b.ServiceProvider.GetRequiredService<ContextMetadataEditable>().Value = second;

        Assert.Same(first, a.ServiceProvider.GetRequiredService<ContextMetadata>());
        Assert.Same(first, a.ServiceProvider.GetRequiredService<ContextMetadata>());
        Assert.Same(second, b.ServiceProvider.GetRequiredService<ContextMetadata>());
        Assert.Same(
            a.ServiceProvider.GetRequiredService<ContextMetadataEditable>(),
            a.ServiceProvider.GetRequiredService<IContextMetadataFactory>());
    }

    [Fact]
    public void ResolvingBeforeAssignmentFailsAndAssignmentAfterResolvingIsRejected()
    {
        using var provider = Build(services => services.AddContextMetadata<ContextMetadataEditable>());
        using var scope = provider.CreateScope();
        var editable = scope.ServiceProvider.GetRequiredService<ContextMetadataEditable>();
        Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<ContextMetadata>());

        var chosen = new ContextMetadata(Guid.NewGuid());
        editable.Value = chosen;
        Assert.Same(chosen, scope.ServiceProvider.GetRequiredService<ContextMetadata>());
        Assert.Throws<InvalidOperationException>(() => editable.Value = new ContextMetadata(Guid.NewGuid()));
    }

    [Fact]
    public void DerivedMetadataResolvesAsItsOwnTypeAndAsTheBase()
    {
        using var provider = Build(services => services.AddContextMetadata<ContextMetadataEditable, JobMetadata>());
        using var scope = provider.CreateScope();
        var value = new JobMetadata(Guid.NewGuid(), "job-1");
        scope.ServiceProvider.GetRequiredService<ContextMetadataEditable>().Value = value;

        Assert.Same(value, scope.ServiceProvider.GetRequiredService<JobMetadata>());
        Assert.Same(value, scope.ServiceProvider.GetRequiredService<ContextMetadata>());
        Assert.Throws<ArgumentException>(() => new JobMetadata(Guid.Empty, "job-1"));
    }

    [Fact]
    public void FactoryCreatingAnotherMetadataTypeIsRejected()
    {
        using var provider = Build(services => services.AddContextMetadata<ContextMetadataEditable, JobMetadata>());
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ContextMetadataEditable>().Value = new ContextMetadata(Guid.NewGuid());

        var failure = Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<JobMetadata>());
        Assert.Contains(nameof(JobMetadata), failure.Message);
    }

    [Fact]
    public void LastRegisteredFactoryWins()
    {
        using var provider = Build(services => services
            .AddContextMetadata<ContextMetadataEditable>()
            .AddContextMetadata<FixedFactory>());
        using var scope = provider.CreateScope();

        Assert.Same(FixedFactory.Value, scope.ServiceProvider.GetRequiredService<ContextMetadata>());
    }
}
