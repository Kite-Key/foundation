using KiteKey.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using Testcontainers.PostgreSql;

namespace KiteKey.Tests;

public sealed class EnumConversionTests(EnumConversionTests.Database database) : IClassFixture<EnumConversionTests.Database>
{
	public sealed class Database : IAsyncLifetime
	{
		private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();

		internal string ConnectionString => _postgres.GetConnectionString();

		public async Task InitializeAsync()
		{
			await _postgres.StartAsync();
			await using var context = new Store(ConnectionString);
			await context.Database.EnsureCreatedAsync();
		}

		public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();
	}

	private enum Status
	{
		Draft,
		ReadOnly,
		Closed,
	}

	private sealed class Row
	{
		public Guid Id { get; set; } = Guid.NewGuid();
		public Status Default { get; set; }
		public Status Short { get; set; }
		public Status Unbounded { get; set; }
		public Status? Optional { get; set; }
	}

	private sealed class Store(string connectionString) : DbContext
	{
		public DbSet<Row> Rows => Set<Row>();

		protected override void OnConfiguring(DbContextOptionsBuilder options) => options.UseNpgsql(connectionString);

		protected override void OnModelCreating(ModelBuilder modelBuilder)
		{
			modelBuilder.Entity<Row>(row =>
			{
				row.ToTable("rows");
				row.Property(r => r.Default).HasEnumConversion();
				row.Property(r => r.Short).HasEnumConversion(12);
				row.Property(r => r.Unbounded).HasEnumConversion(null);
				row.Property(r => r.Optional).HasEnumConversion();
			});
		}
	}

	private static PropertyBuilder<Status> StatusProperty() => new ModelBuilder().Entity<Row>().Property(r => r.Default);

	private static PropertyBuilder<Status?> OptionalStatusProperty() => new ModelBuilder().Entity<Row>().Property(r => r.Optional);

	private sealed record Column(string Type, int? Length, bool Nullable);

	// Reads the stored value directly, bypassing EF, so the test sees what is really in the column.
	private async Task<object?> StoredValueAsync(string column, Guid id)
	{
		await using var connection = new NpgsqlConnection(database.ConnectionString);
		await connection.OpenAsync();
		await using var command = new NpgsqlCommand($"select \"{column}\" from rows where \"Id\" = @id", connection);
		command.Parameters.AddWithValue("id", id);
		var value = await command.ExecuteScalarAsync();
		return value is DBNull ? null : value;
	}

	[Fact]
	public async Task ColumnsAreStringsWithTheRequestedLength()
	{
		await using var connection = new NpgsqlConnection(database.ConnectionString);
		await connection.OpenAsync();
		await using var command = new NpgsqlCommand(
			"select column_name, data_type, character_maximum_length, is_nullable from information_schema.columns where table_name = 'rows'",
			connection);
		var columns = new Dictionary<string, Column>();
		await using (var reader = await command.ExecuteReaderAsync())
		{
			while (await reader.ReadAsync())
			{
				columns[reader.GetString(0)] = new Column(reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetInt32(2), reader.GetString(3) == "YES");
			}
		}

		Assert.Equal(new Column("character varying", 40, false), columns["Default"]);
		Assert.Equal(new Column("character varying", 12, false), columns["Short"]);
		Assert.Equal(new Column("text", null, false), columns["Unbounded"]);
		Assert.Equal(new Column("character varying", 40, true), columns["Optional"]);
	}

	[Fact]
	public async Task StoresTheMemberNameAndReadsItBack()
	{
		var row = new Row { Default = Status.ReadOnly, Short = Status.Closed, Unbounded = Status.Draft, Optional = Status.ReadOnly };
		await using (var context = new Store(database.ConnectionString))
		{
			context.Rows.Add(row);
			await context.SaveChangesAsync();
		}

		Assert.Equal("ReadOnly", await StoredValueAsync("Default", row.Id));
		Assert.Equal("Closed", await StoredValueAsync("Short", row.Id));
		Assert.Equal("Draft", await StoredValueAsync("Unbounded", row.Id));
		Assert.Equal("ReadOnly", await StoredValueAsync("Optional", row.Id));

		await using var reload = new Store(database.ConnectionString);
		var loaded = await reload.Rows.SingleAsync(r => r.Id == row.Id);
		Assert.Equal(Status.ReadOnly, loaded.Default);
		Assert.Equal(Status.Closed, loaded.Short);
		Assert.Equal(Status.Draft, loaded.Unbounded);
		Assert.Equal(Status.ReadOnly, loaded.Optional);
	}

	[Fact]
	public async Task NullableEnumRoundTripsNull()
	{
		var row = new Row { Optional = null };
		await using (var context = new Store(database.ConnectionString))
		{
			context.Rows.Add(row);
			await context.SaveChangesAsync();
		}

		Assert.Null(await StoredValueAsync("Optional", row.Id));
		await using var reload = new Store(database.ConnectionString);
		Assert.Null((await reload.Rows.SingleAsync(r => r.Id == row.Id)).Optional);
	}

	[Fact]
	public async Task QueriesTranslateComparisonsAgainstTheName()
	{
		var drafts = new Row { Default = Status.Draft, Optional = Status.Closed };
		var readOnly = new Row { Default = Status.ReadOnly, Optional = Status.Closed };
		var none = new Row { Default = Status.ReadOnly, Optional = null };
		await using var context = new Store(database.ConnectionString);
		context.Rows.AddRange(drafts, readOnly, none);
		await context.SaveChangesAsync();

		Guid[] ids = [drafts.Id, readOnly.Id, none.Id];
		var matches = await context.Rows
			.Where(r => ids.Contains(r.Id) && r.Default == Status.ReadOnly && r.Optional == Status.Closed)
			.Select(r => r.Id)
			.ToListAsync();

		Assert.Equal([readOnly.Id], matches);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	[InlineData(7)] // "ReadOnly" has eight characters
	public void RejectsALengthThatCannotHoldEveryMemberName(int maxLength)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => StatusProperty().HasEnumConversion(maxLength));
		Assert.Throws<ArgumentOutOfRangeException>(() => OptionalStatusProperty().HasEnumConversion(maxLength));
	}

	[Theory]
	[InlineData(8)]
	[InlineData(40)]
	[InlineData(null)]
	public void AcceptsALengthThatHoldsEveryMemberName(int? maxLength)
	{
		Assert.NotNull(StatusProperty().HasEnumConversion(maxLength));
		Assert.NotNull(OptionalStatusProperty().HasEnumConversion(maxLength));
	}
}
