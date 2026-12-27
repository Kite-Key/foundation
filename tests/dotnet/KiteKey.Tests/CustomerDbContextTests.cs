using KiteKey.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace KiteKey.Tests;

public sealed class CustomerDbContextTests(CustomerDbContextTests.Database database) : IClassFixture<CustomerDbContextTests.Database>
{
    public sealed class Database : IAsyncLifetime
    {
        private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();

        internal string ConnectionString => _postgres.GetConnectionString();

        internal DbContextOptions Options => new DbContextOptionsBuilder()
            .UseNpgsql(ConnectionString).Options;

        public async Task InitializeAsync()
        {
            await _postgres.StartAsync();
            await using var context = new Store(Options, new ContextMetadata(Guid.NewGuid()));
            await context.Database.EnsureCreatedAsync();
        }

        public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();
    }

    private sealed class Folder : ICustomerRecord
    {
        public Guid Id { get; set; }
        public Guid CustomerId { get; set; }
    }

    private sealed class Item : ICustomerRecord, IChangeTracked
    {
        public Guid Id { get; set; }
        public Guid CustomerId { get; set; }
        public Guid? FolderId { get; set; }
        public string Name { get; set; } = "initial";
        public bool Archived { get; set; }
        public DateTime DatabaseCreationTimestamp { get; set; }
        public DateTime DatabaseModificationTimestamp { get; set; }
    }

    private sealed class Store(DbContextOptions options, ContextMetadata metadata, TimeProvider? clock = null)
        : CustomerDbContext(options, metadata, clock)
    {
        protected override void ConfigureModel(ModelBuilder builder)
        {
            builder.Entity<Item>().HasQueryFilter("Active", item => !item.Archived);
            builder.Entity<Item>().HasOne<Folder>().WithMany()
                .HasForeignKey(item => new { item.CustomerId, item.FolderId })
                .HasPrincipalKey(folder => new { folder.CustomerId, folder.Id });
        }
    }

    private sealed class InvalidStore(DbContextOptions options, ContextMetadata metadata)
        : CustomerDbContext(options, metadata)
    {
        protected override void ConfigureModel(ModelBuilder builder) =>
            builder.Entity<Item>().HasOne<Folder>().WithMany().HasForeignKey(item => item.FolderId);
    }

    private sealed class UnmarkedStore(DbContextOptions options, ContextMetadata metadata)
        : CustomerDbContext(options, metadata)
    {
        protected override void ConfigureModel(ModelBuilder builder) =>
            builder.Entity("Unmarked").Property<Guid>("CustomerId");
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void MissingScopeAndUnqualifiedRelationshipsFailClosed()
    {
        Assert.Throws<ArgumentException>(() => new ContextMetadata(Guid.Empty));
        Assert.Throws<ArgumentNullException>(() => new Store(database.Options, null!));
        var scope = new ContextMetadata(Guid.NewGuid());
        using var invalid = new InvalidStore(database.Options, scope);
        Assert.Contains("must pair both CustomerId", Assert.Throws<InvalidOperationException>(() => invalid.Model).Message);
        using var unmarked = new UnmarkedStore(database.Options, scope);
        Assert.Contains("does not implement ICustomerRecord", Assert.Throws<InvalidOperationException>(() => unmarked.Model).Message);
    }

    [Fact]
    public async Task ContextsFromScopedMetadataShareOneModelAndStayIsolated()
    {
        await using var provider = new ServiceCollection()
            .AddContextMetadata<ContextMetadataEditable>()
            .AddDbContext<Store>(options => options.UseNpgsql(database.ConnectionString))
            .BuildServiceProvider(validateScopes: true);
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();
        first.ServiceProvider.GetRequiredService<ContextMetadataEditable>().Value = new ContextMetadata(Guid.NewGuid());
        second.ServiceProvider.GetRequiredService<ContextMetadataEditable>().Value = new ContextMetadata(Guid.NewGuid());
        var a = first.ServiceProvider.GetRequiredService<Store>();
        var b = second.ServiceProvider.GetRequiredService<Store>();
        Assert.Same(a.Model, b.Model);

        a.Add(new Item { Name = "A" });
        await a.SaveChangesAsync();
        b.Add(new Item { Name = "B" });
        await b.SaveChangesAsync();

        Assert.Equal("A", (await a.Set<Item>().AsNoTracking().SingleAsync()).Name);
        Assert.Equal("B", (await b.Set<Item>().AsNoTracking().SingleAsync()).Name);
    }

    [Fact]
    public async Task ContextCannotBeResolvedForAScopeWithoutMetadata()
    {
        await using var provider = new ServiceCollection()
            .AddContextMetadata<ContextMetadataEditable>()
            .AddDbContext<Store>(options => options.UseNpgsql(database.ConnectionString))
            .BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();

        Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<Store>());
    }

    [Fact]
    public async Task CachedModelUsesCurrentCustomerAndPreservesApplicationFilters()
    {
        var first = new ContextMetadata(Guid.NewGuid());
        var second = new ContextMetadata(Guid.NewGuid());
        await using var a = new Store(database.Options, first);
        await using var b = new Store(database.Options, second);
        Assert.Same(a.Model, b.Model);

        a.AddRange(new Item { Name = "A" }, new Item { Archived = true });
        a.SaveChanges();
        b.Add(new Item { Name = "B" });
        await b.SaveChangesAsync();

        Assert.Equal("B", (await b.Set<Item>().AsNoTracking().SingleAsync()).Name);
        Assert.Equal("A", (await a.Set<Item>().AsNoTracking().SingleAsync()).Name);
        Assert.Equal(2, await a.Set<Item>().IgnoreQueryFilters(["Active"]).CountAsync());
    }

    [Fact]
    public async Task TrackedWritesStampOwnershipAndPreserveCreationTime()
    {
        var clock = new Clock();
        var scope = new ContextMetadata(Guid.NewGuid());
        await using var store = new Store(database.Options, scope, clock);
        var item = new Item();
        store.Add(item);
        await store.SaveChangesAsync();
        Assert.Equal(scope.CustomerId, item.CustomerId);
        Assert.Equal(clock.Now.UtcDateTime, item.DatabaseCreationTimestamp);
        Assert.Equal(item.DatabaseCreationTimestamp, item.DatabaseModificationTimestamp);

        store.ChangeTracker.Clear();
        clock.Now = clock.Now.AddHours(1);
        store.Update(new Item { Id = item.Id, CustomerId = scope.CustomerId, Name = "changed" });
        store.SaveChanges();
        var saved = await store.Set<Item>().AsNoTracking().SingleAsync();
        Assert.Equal("changed", saved.Name);
        Assert.Equal(DateTime.UnixEpoch, saved.DatabaseCreationTimestamp);
        Assert.Equal(clock.Now.UtcDateTime, saved.DatabaseModificationTimestamp);
        Assert.Equal(DateTimeKind.Utc, saved.DatabaseModificationTimestamp.Kind);
    }

    [Fact]
    public async Task RejectsForeignInsertsAndReassignment()
    {
        var scope = new ContextMetadata(Guid.NewGuid());
        await using var store = new Store(database.Options, scope);
        store.Add(new Item { CustomerId = Guid.NewGuid() });
        Assert.Throws<InvalidOperationException>(() => store.SaveChanges());
        store.ChangeTracker.Clear();

        var item = new Item();
        store.Add(item);
        await store.SaveChangesAsync();
        item.CustomerId = Guid.NewGuid();
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveChangesAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DetachedWriteCannotTargetAnotherCustomersRow(bool delete)
    {
        await using var owner = new Store(database.Options, new ContextMetadata(Guid.NewGuid()));
        var item = new Item();
        owner.Add(item);
        owner.SaveChanges();
        await using var other = new Store(database.Options, new ContextMetadata(Guid.NewGuid()));
        var stub = new Item { Id = item.Id, CustomerId = other.ContextMetadata.CustomerId, Name = "changed" };
        if (delete)
            other.Remove(stub);
        else
            other.Update(stub);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => other.SaveChangesAsync());
        Assert.Equal("initial", (await owner.Set<Item>().AsNoTracking().SingleAsync()).Name);
    }

    [Fact]
    public async Task CompositeForeignKeyRejectsCrossCustomerLink()
    {
        await using var owner = new Store(database.Options, new ContextMetadata(Guid.NewGuid()));
        var folder = new Folder();
        owner.Add(folder);
        await owner.SaveChangesAsync();
        owner.Add(new Item { FolderId = folder.Id });
        await owner.SaveChangesAsync();

        await using var other = new Store(database.Options, new ContextMetadata(Guid.NewGuid()));
        other.Add(new Item { FolderId = folder.Id });
        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => other.SaveChangesAsync());
        var error = Assert.IsType<Npgsql.PostgresException>(failure.InnerException);
        Assert.Equal(Npgsql.PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
    }
}
