# Foundation architecture

This repository intentionally excludes application configuration files, API
credentials, bug-report models, payment/search/AI integrations, and any
Delphinium-specific behavior. Source implementations were adapted from
Delphinium Common and Data (copyright Taylor White / Delphinium contributors); the
repository is distributed under the MIT license in `LICENSE`. Changes include
neutral namespaces, mail defaults, SMTP settings and validation, and recipient
filtering. Delphinium's separate migration removes extracted implementations
while retaining application-specific adapters.

## Core

```mermaid
flowchart LR
    Caller --> Cache[KeyedCacheSync / KeyedCacheAsync]
    Cache --> Loader[Consumer loader]
    Caller --> Multi[DictionaryList]
    Caller --> Lock[AsyncLock / Debouncer / Throttler]
    Caller --> Reader[SpanReader]
    Caller --> Helpers[Collection / string / enum / date / reflection helpers]
    Caller --> Files[FileRotation and physical file adapters]
```

| Original Delphinium Common path | Foundation destination |
| --- | --- |
| `Common/Delphinium.Common.Shared/Utility/Caching/*.cs` | `src/dotnet/KiteKey.Core/Caching/*.cs` |
| `Common/Delphinium.Common.Shared/Collections/*.cs` | `src/dotnet/KiteKey.Core/Collections/*.cs` |
| `Common/Delphinium.Common.Shared/Utility/Concurrency/*.cs` | `src/dotnet/KiteKey.Core/Concurrency/*.cs` |
| `Common/Delphinium.Common.Shared/Utility/SpanReader.cs` | `src/dotnet/KiteKey.Core/Text/SpanReader.cs` |
| `Common/Delphinium.Common.Shared/Extensions/AsyncEnumerableExtensions.cs`, `CancellationTokenExtensions.cs`, `DateTimeExtensions.cs`, `DelegateExtensions.cs`, `EnumerableExtensions.cs`, `EnumExtensions.cs`, `ExceptionExtensions.cs`, `ExpressionExtensions.cs`, `ListExtensions.cs`, `LongExtensions.cs`, `RegexExtensions.cs`, `SemaphoreSlimExtensions.cs`, `SetExtensions.cs`, `StringExtensions.cs`, `TextReaderExtensions.cs`, `TypeExtensions.cs` | `src/dotnet/KiteKey.Core/Extensions/` (same filenames) |
| `Common/Delphinium.Common.Shared/Attributes/{Hidden,MapsTo,Searchable,Sortable,Transferable,Validated}Attribute.cs` | `src/dotnet/KiteKey.Core/Attributes/` (same filenames) |
| `Common/Delphinium.Common.Shared/Models/Base/{SimpleValueBase,StringValueBase}.cs`, `Models/Calendars/CalendarUnit.cs` | `src/dotnet/KiteKey.Core/Models/` (same relative paths) |
| `Common/Delphinium.Common.Shared/Utility/Files/**/*.cs` | `src/dotnet/KiteKey.Core/Utility/Files/` (same relative paths) |
| `Common/Delphinium.Common.Shared/Utility/{DebugHelper,DisposableStream,SlugHelper,StringHelper}.cs` | `src/dotnet/KiteKey.Core/Utility/` (same filenames; stream/slug rewritten to remove unsafe or domain-specific behavior) |

Core's async enumerable operations intentionally omit duplicates of the .NET 10
`System.Linq.AsyncEnumerable` API. `FileRotation` sorts by parsed timestamp
instead of filename, and the physical directory adapter rejects traversal.
`DisposableStream` consistently releases owned resources for sync and async
disposal.

## Hosting

```mermaid
flowchart LR
    Config[IConfiguration] --> Required[Required value / dev fallback]
    Config --> Options[Validated options binding]
    Scope[IServiceScope] --> Wrapper[ScopeValue T]
    Wrapper --> Consumer[Scoped service]
    Assembly[Assembly] --> Discovery[FindServices / TypeHelper]
    Discovery --> Consumer
```

| Original Delphinium Common path | Foundation destination |
| --- | --- |
| `Common/Delphinium.Common.Shared/Extensions/ConfigurationExtensions.cs` | `src/dotnet/KiteKey.Hosting/ConfigurationExtensions.cs` |
| `Common/Delphinium.Common.Shared/Extensions/ServiceCollectionExtensions.cs` (portable methods only) | `src/dotnet/KiteKey.Hosting/ServiceCollectionExtensions.cs` |
| `Common/Delphinium.Common.Shared/Services/ScopeValue.cs` | `src/dotnet/KiteKey.Hosting/ScopeValue.cs` |
| `Common/Delphinium.Common.Shared/Extensions/{AssemblyExtensions,ServiceScopeExtensions}.cs` | `src/dotnet/KiteKey.Hosting/` (same filenames) |
| `Common/Delphinium.Common.Shared/Utility/{TypeHelper,ServiceSearch}.cs` | `src/dotnet/KiteKey.Hosting/` (same filenames) |
| `Common/Delphinium.Common.Shared/Configuration/IConfigurationSettings.cs` | `src/dotnet/KiteKey.Hosting/IConfigurationSettings.cs` |

## Mail

```mermaid
flowchart LR
    App --> Settings[MailSettings from application]
    App --> Builder[PlainTextEmailBuilder]
    App --> Sender[IMailSender / MailSender]
    Settings --> Sender
    Sender --> Allowlist{Recipient allowlist}
    Allowlist -->|allowed| SMTP[SmtpClient]
    Allowlist -->|rejected| Skip[No network send]
```

| Original Delphinium Common path | Foundation destination |
| --- | --- |
| `Common/Delphinium.Common.WebServices/Mail/IMailSender.cs` | `src/dotnet/KiteKey.Mail/IMailSender.cs` |
| `Common/Delphinium.Common.WebServices/Mail/MailSender.cs` | `src/dotnet/KiteKey.Mail/MailSender.cs` |
| `Common/Delphinium.Common.WebServices/Mail/MailSettings.cs` | `src/dotnet/KiteKey.Mail/MailSettings.cs` |
| `Common/Delphinium.Common.WebServices/Mail/PlainTextEmailBuilder.cs` | `src/dotnet/KiteKey.Mail/PlainTextEmailBuilder.cs` |

## Customer-scoped data

`KiteKey.EntityFrameworkCore` is independent of Core, Hosting, Mail, any identity
system and any particular database provider. The application owns authentication,
membership checks, roles, additional filters, provider setup and migrations.

| Delphinium Data source | Foundation adaptation |
| --- | --- |
| `Delphinium.Data.Shared/Models/Base/{IRecord,IChangeTracked}.cs` | `IRecord` retains the shared GUID identifier. Soft deletion is an application policy. `ICustomerRecord` adds ownership. `IChangeTracked` retains creation and modification timestamps. |
| `Delphinium.Data.Database.Shared/Metadata/ContextMetadata.cs` | Immutable nonempty customer identifier and optional user identifier. Derive from it for extra values. No employee bypass, ambient HTTP context or disabled-filter mode. See [scope metadata](#scope-metadata-the-delphinium-and-ourgov-pattern). |
| `Metadata/{IContextMetadataFactory,ContextMetadataEditable}.cs`, `Extensions/ServiceCollectionExtensions.cs` (`AddContextMetadata`) | Same names and shape, with fail-closed `ContextMetadataEditable`. `ContextMetadataHttp` stays in each application. |
| `Setup/{CommonBuilder,CacheKeyFactory}.cs`, `Configuration/Base/FilteredEntityConfigurationBase.cs` | `CustomerDbContext` applies a named `KiteKey.Customer` filter to each marked root after `ConfigureModel`. The filter reads the querying context, not a constant from the first customer. All customers share the model. |
| `Handlers/{ChangeTrackedHandler,EntityHandlerBase}.cs` | Synchronous and asynchronous tracked saves use one UTC instant from `TimeProvider` per save, preserve creation time on update and validate ownership. |

```mermaid
flowchart LR
    Scope[Verified request or job] --> Metadata[ContextMetadata]
    Metadata --> Context[CustomerDbContext]
    Context --> Reads[Named customer filter]
    Context --> Writes[Validate original and current owner]
    Writes --> Guard[Customer concurrency predicate]
    Reads --> Database[(Shared database)]
    Guard --> Database
```

### Scope metadata (the Delphinium and OurGov pattern)

Delphinium and OurGov create one `ContextMetadata` per request or job and hand it to the
database context through dependency injection. The same shape is kept here, so code written
against either application ports by changing a namespace, with three deliberate safety changes.

| Delphinium and OurGov | KiteKey.EntityFrameworkCore | Notes |
| --- | --- | --- |
| `ContextMetadata` (`CustomerId`, `UserId`, roles, `DefaultFiltersEnabled`; OurGov adds `GoverningBodyId`) | `ContextMetadata` | Derive a record for extra values such as `GoverningBodyId`. No roles, no filters-off flag. |
| `IContextMetadataFactory.Create()` | `IContextMetadataFactory` | Unchanged. Called once per scope. |
| `ContextMetadataEditable` (`Value`, defaulting to `new ContextMetadata(false)`) | `ContextMetadataEditable` | Same `Value` property. For jobs, migrations, design time and tests. |
| `ContextMetadataHttp` (reads claims or cookies) | **Not extracted** | Claim, cookie and extra-value names are application-specific, so each application keeps its own. |
| `AddContextMetadata<TFactory>()` | `AddContextMetadata<TFactory>()` and `AddContextMetadata<TFactory, TMetadata>()` | Same three registrations. The second overload also resolves a derived metadata type. The last registration wins. |
| `AddDbContexts<TFactory>()`, `DesignTimeContextFactoryBase`, `CommonBuilder` | **Not extracted** | Provider, schema and migration wiring stays in the application. |
| `CacheKeyFactory` (one cached model per metadata value) | Not needed | The filter reads the querying context, so every customer shares one model. |

```mermaid
sequenceDiagram
    participant Host as Request or job host
    participant Container as Scoped container
    participant Factory as IContextMetadataFactory
    participant Context as CustomerDbContext
    Host->>Container: CreateScope()
    Host->>Factory: verify the customer, then supply it (Http reads it, Editable.Value is assigned)
    Host->>Container: resolve the application context
    Container->>Factory: Create() once for the scope
    Factory-->>Container: immutable ContextMetadata
    Container->>Context: new context(options, metadata)
    Context-->>Host: queries filtered by that customer
```

Differences from Delphinium and OurGov, on purpose:

- **No unfiltered mode.** `new ContextMetadata(false)` is gone and `Guid.Empty` is rejected. Work that is not customer-scoped (sign-in, membership lookup, migrations, metering) uses a different context type with no customer-owned sets.
- **No employee bypass.** Roles are not part of the metadata. Give staff the scope of the one job they are working on, never a disabled filter.
- **No silent late edits and no silent defaults.** A context captures its metadata when it is built. `ContextMetadataEditable.Value` throws when read or created before it is assigned, and throws when assigned after first use. Delphinium defaulted to "no filters" and ignored late edits.
- **Errors are not swallowed.** Delphinium's `ContextMetadataHttp` returned a match-nothing value so logins could proceed. An application factory should throw when a request has no verified customer, and sign-in code should use the non-customer context.

```csharp
// API host: the factory is the application's own, as in Delphinium and OurGov.
builder.Services.AddHttpContextAccessor();
builder.Services.AddContextMetadata<ContextMetadataHttp, AppMetadata>();
builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));

// Application-owned: KiteKey has no HTTP dependency.
public sealed class ContextMetadataHttp(IHttpContextAccessor accessor) : IContextMetadataFactory
{
    public ContextMetadata Create()
    {
        var http = accessor.HttpContext ?? throw new InvalidOperationException("No request is active.");
        return http.Items[VerifiedMetadata.Key] as AppMetadata // stored by middleware after checking the membership
            ?? throw new InvalidOperationException("The request has no verified customer.");
    }
}

// Worker, migrator and tests: assign the scope's metadata before resolving anything that needs it.
await using var scope = provider.CreateAsyncScope();
scope.ServiceProvider.GetRequiredService<ContextMetadataEditable>().Value = new AppMetadata(customerId, userId);
var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
```

### Mapping and writes

- Implement `ICustomerRecord` on the non-owned root of each customer-owned hierarchy. `CustomerId` is reserved: a mapped property with this name on an unmarked entity fails model creation. Types without a marker or that property are **unfiltered**; review model coverage when adding entities. Owned values rely on their owner.
- Use ordinary entity configurations inside `ConfigureModel`, for example `builder.ApplyConfigurationsFromAssembly(typeof(Store).Assembly)`. Put additional policies in their own named filters. Keep customer and role values out of model-building branches. Do not pool a context across customers.
- A value generator reads the active context when an inserted record has no owner. An explicit conflicting owner or attempted change of owner fails the save. `CustomerId` is also a concurrency token: a detached update or delete using another customer's row identifier and the active customer's ownership matches no row and raises `DbUpdateConcurrencyException`.
- Store enums by name with `HasEnumConversion()` (from Delphinium's `PropertyBuilderExtensions`, default length 40, nullable overload included). A length that is not positive or is shorter than the longest member name throws at model build. Delphinium's comma-delimited list converters are not extracted: EF Core 10 and Npgsql map `List<string>`, `List<Guid>` and string-converted `List<TEnum>` to native arrays.
- Both sides of a relationship between customer records must pair `CustomerId` in the same key position. For example, a dependent `(CustomerId, FolderId)` references a principal `(CustomerId, Id)`. Configure this explicitly; the context rejects unqualified relationships. Model shared links as explicit customer-owned entities rather than implicit join tables.

```csharp
protected override void ConfigureModel(ModelBuilder builder)
{
    builder.Entity<Item>().HasOne<Folder>().WithMany()
        .HasForeignKey(item => new { item.CustomerId, item.FolderId })
        .HasPrincipalKey(folder => new { folder.CustomerId, folder.Id });
}
```

### Boundaries

Use a new context per customer. Do not attach untrusted graphs or use tracked
objects as proof of permission. `IgnoreQueryFilters` can bypass filters.
`ExecuteUpdate` and `ExecuteDelete` use the query but skip tracked save checks
and timestamps. Direct SQL can bypass both. Restrict these paths separately and
never allow bulk updates to change ownership. The package does not filter
external storage or provide customer-specific role checks.

The tests run against disposable PostgreSQL via Testcontainers; no connection to
an application database is needed. Neither the provider nor Testcontainers is
part of the published package.

## Remaining Common.Shared candidates and migration blockers

| Source path(s) | Reason not moved |
| --- | --- |
| `Attributes/NoIncludeAttribute.cs` | Application navigation-loading convention, independent of customer isolation. |
| `Attributes/ObfuscateAttribute.cs`, `Models/DataTransfer/ObfuscateStyle.cs`, `Utility/Obfuscater.cs` | Couple an authorization/data-transfer policy to ad-hoc randomization (including a hard-coded date origin); unsafe for sensitive-data masking. |
| `Configuration/{AlgoliaSettings,AzureAiSettings,BlogSettings,DelphiniumSettings,OpenAiSettings,StripeSettings,VoiceLiveSettings}.cs`, `Extensions/ConfigurationBuilderExtensions.cs`, `Services/HostEnvironment.cs` | App/vendor-specific settings, shared-secrets lookup, or Delphinium default. |
| `Models/Bugs/*.cs`, `Models/Calendars/TimeInterval.cs` | Application bug/metric definitions, including congressional-session interval. |
| `Services/Options/{IWritableOptions,WritableOptionsJson}.cs` | Reads and rewrites a mutable JSON settings file (potential secrets), with no atomic update or cross-process coordination; a separate reviewed persistence design would be needed. |
| `Services/Serialization/Newtonsoft/Converters/HumanReadableEnumConverter.cs` | Newtonsoft-specific integration; adding this to Core would impose an unnecessary third-party runtime dependency. |
| `Utility/SlugHelper.cs`'s `GovernmentIdToSlug` method | Domain-specific government identifier conversion; generic methods ported. |
| `Utility/DisposableStream.cs` legacy lifetime and `Utility/Files/FileRotation.cs` legacy ordering behavior | Replaced by corrected portable implementations, rather than copying those implementations verbatim. |
