# Kite & Key .NET foundation

Portable components extracted and adapted from Delphinium Common and Data. Requires .NET 10.
All packages are MIT licensed; the repository's `LICENSE` and this README are included
in each package. Package builds normalize source paths, and symbol packages include
portable PDBs and GitHub Source Link without local machine paths.

| Package | Dependency | Contents |
| --- | --- | --- |
| `KiteKey.Core` | .NET 10 only | Keyed caches, collections, async/concurrency, text/date/enum/reflection helpers, file rotation and file abstractions |
| `KiteKey.Hosting` | Microsoft.Extensions configuration/DI/hosting/options 10.0.16 | Required configuration, development defaults, validated options, scoped values, service discovery |
| `KiteKey.Mail` | `KiteKey.Core`, Microsoft.Extensions.Logging.Abstractions 10.0.16 | SMTP sender, recipient allowlist, plain text mail builder |
| `KiteKey.EntityFrameworkCore` | Microsoft.EntityFrameworkCore 10.0.16, Microsoft.Extensions.DependencyInjection.Abstractions 10.0.16 | Customer-scoped queries and tracked writes, record contracts, automatic timestamps, scope metadata factory and registration, enum-as-string column mapping |

## Customer-scoped data

Install `KiteKey.EntityFrameworkCore` and your application's EF Core 10 provider.
Create a fresh, non-pooled context per request or job. Supply a scoped
`ContextMetadata` from a verified customer membership or job assignment,
never directly from a request parameter.

```csharp
using KiteKey.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

public sealed class Store(DbContextOptions<Store> options, ContextMetadata metadata)
    : CustomerDbContext(options, metadata)
{
    public DbSet<Note> Notes => Set<Note>();
}

public sealed class Note : ICustomerRecord, IChangeTracked
{
    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public string Text { get; set; } = "";
    public DateTime DatabaseCreationTimestamp { get; set; }
    public DateTime DatabaseModificationTimestamp { get; set; }
}
```

The context fills an unset `CustomerId` on insert. Customer-owned relationships
must pair `CustomerId` on both sides. Use `ConfigureModel` for mapping and
application-specific named filters. Read the [database conventions and limits](docs/architecture.md#customer-scoped-data)
before using bulk writes, raw SQL or privileged access. The package does not
replace authorization or database permissions.

### Supplying the metadata

Delphinium and OurGov's `ContextMetadata` pattern is available here: `IContextMetadataFactory`
creates the scope's metadata once, `ContextMetadataEditable` lets a job, migration or test assign
it by hand, and `AddContextMetadata<TFactory>()` registers the scoped `ContextMetadata`.
`ContextMetadataHttp` is not included because it reads application-specific claims; write one per
application. Unlike those applications there is no filters-off mode, no employee bypass, and an
unassigned `ContextMetadataEditable` throws instead of defaulting. See the
[scope metadata mapping](docs/architecture.md#scope-metadata-the-delphinium-and-ourgov-pattern).

```csharp
services.AddContextMetadata<ContextMetadataEditable>();
services.AddDbContext<Store>(options => options.UseNpgsql(connectionString));

await using var scope = provider.CreateAsyncScope();
scope.ServiceProvider.GetRequiredService<ContextMetadataEditable>().Value = new ContextMetadata(customerId, userId);
var store = scope.ServiceProvider.GetRequiredService<Store>();
```

### Enums as strings

`HasEnumConversion()` is Delphinium's enum-as-string mapping: the column holds the member name
(`"ReadOnly"`) rather than its number, so reordering or inserting members cannot change what
existing rows mean. The default column length is 40 (`PropertyBuilderExtensions.DefaultEnumMaxLength`);
pass a length, or `null` for an unbounded column. A length that is not positive or is shorter than the
longest member name throws when the model is built, instead of failing on a later write. A nullable
overload covers `TEnum?`.

```csharp
public sealed class NoteConfiguration : IEntityTypeConfiguration<Note>
{
    public void Configure(EntityTypeBuilder<Note> builder)
    {
        builder.Property(note => note.Status).HasEnumConversion();
        builder.Property(note => note.Visibility).HasEnumConversion(20);
    }
}
```

Delphinium's comma-delimited list converters are deliberately not included. EF Core 10 with Npgsql
already maps `List<string>`, `List<Guid>` and `List<TEnum>` (with `ElementType().HasConversion<string>()`)
to native PostgreSQL arrays that `Contains` can query.

## Core and mail

`KiteKey.Core` caches are not thread-safe:
coordinate access externally when sharing instances across threads. .NET 10 supplies
most async LINQ operations: Core deliberately omits duplicate extension signatures
to avoid ambiguous method calls. File rotation manages paths supplied by the caller;
the physical directory abstraction rejects paths escaping its root. `Obfuscate` is
cosmetic, not a way to anonymize sensitive data. SMTP settings
must be supplied by the consuming app; this repository contains no credentials.
Omit the allowlist only when arbitrary recipients are intended (such as production).
Mail messages are owned and disposed by the caller. `MailSender` owns its SMTP
clients and releases them after each send.

```csharp
using KiteKey.Hosting;
using KiteKey.Mail;
using Microsoft.Extensions.DependencyInjection;

services.AddScopeValue<RequestContext>();
services.AddOptionsValidated<MyOptions>("MyOptions");
using IServiceScope scope = provider.CreateScope();
scope.SetScopeValue(new RequestContext());

using MailSender sender = new(
    new MailSettings { SmtpServer = "smtp.example.com", FromAddress = "sender@example.com" },
    allowedDestinations: ["recipient@example.com"]);
using var message = sender.CreateMailMessage("recipient@example.com", "Hello", "Plain text");
// await sender.SendAsync(message);
```

## Build and publish

Run `dotnet test KiteKey.sln -c Release` with Docker running (the database
tests start a disposable PostgreSQL instance), then
`dotnet pack KiteKey.sln -c Release -o artifacts`.

CI packs on pull requests and main pushes. The active NuGet.org trusted-publishing
policy is owned by the **KiteKey** NuGet organization and trusts GitHub owner
`Kite-Key`, repository `foundation`, workflow `release.yml`, and environment
`nuget`. Its scope is the **exact IDs** `KiteKey.Core`, `KiteKey.Hosting`,
`KiteKey.Mail` and `KiteKey.EntityFrameworkCore`, not a `KiteKey.*` wildcard. The GitHub repository variable
`NUGET_USER` is `taylorchasewhite`, the NuGet.org **policy creator** required
by `NuGet/login@v1`—not the organization name `KiteKey` or an email address.
Protect the `nuget` environment and release tags. Only after verifying tests,
contents, ownership, and a **new, unpublished version**, tag that version on
`main` as `v<major>.<minor>.<patch>`. All four packages share the version.
The workflow uses OIDC and a short-lived token, not a saved API key.

See [architecture and source mapping](docs/architecture.md).
