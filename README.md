# StangaNetLib.Recurrence

[![.NET CI](https://github.com/StangaNet/StangaNetLib.Recurrence/actions/workflows/main.yml/badge.svg)](https://github.com/StangaNet/StangaNetLib.Recurrence/actions/workflows/main.yml)
![NuGet](https://img.shields.io/badge/nuget-2.0.0-blue)
![.NET](https://img.shields.io/badge/.NET-10.0%20%7C%2011.0-512BD4)

Recurring **calendar rules** and **idempotent occurrence materialization**. This library decides *what* to create and *when*; periodic execution belongs to [`StangaNetLib.Jobs`](https://github.com/StangaNet/StangaNetLib.Jobs) (or your host).

## Installation

```xml
<PackageReference Include="StangaNetLib.Recurrence" Version="2.0.0" />
```

## Supported frameworks

| Package version | Target frameworks | Status |
|---|---|---|
| 2.x | `net10.0`, `net11.0` | Active |
| 1.x (last: 1.0.1) | `net8.0`, `net9.0`, `net10.0` | Deprecated — no further updates, including security fixes |

.NET 8 and .NET 9 reached end of support on November 10, 2026. Projects that still target them can keep using `StangaNetLib.Recurrence` 1.0.1; every new release targets .NET 10 and .NET 11 only.

## How it's built

The 1.x line of this library was written by hand. From 2.0.0, it is developed together with several AI models (cloud-hosted and locally-run), and every change is reviewed by the maintainer before a release.

The 2.x line is an experimental environment: Semantic Versioning is respected, but the library is not guaranteed for critical production use. See [AI in StangaNet development](https://github.com/StangaNet/.github/blob/main/AI.md).

## Core Components

| Namespace | Components | Purpose |
|---|---|---|
| `Abstractions` | `IRecurrenceMaterializer`, `IRecurrenceRuleStore`, `IOccurrenceStore` | Materialize + persistence ports |
| `Models` | `RecurrenceRule`, `Occurrence`, frequencies/status | Domain models |
| `Extensions` | `AddStangaNetLibRecurrence`, `AddStangaNetLibRecurrenceInMemory` | DI |

## Date policy

Rules use **DateOnly** values. "Today" and the materialization horizon are computed in the rule's `TimeZoneId` (default `UTC`). Monthly `DayOfMonth` values that exceed a month's length are **clamped** to the last day of that month.

## Quick Start

```csharp
builder.Services.AddStangaNetLibRecurrenceInMemory(builder.Configuration);
// Optional: builder.Services.AddStangaNetLibConcurrency(); // keyed lock for MaterializeAsync

var rules = sp.GetRequiredService<IRecurrenceRuleStore>();
await rules.SaveAsync(new RecurrenceRule
{
    Id = "rent",
    Frequency = RecurrenceFrequency.Monthly,
    Interval = 1,
    DayOfMonth = 31,
    Start = new DateOnly(2026, 1, 31),
    TimeZoneId = "UTC"
});

var materializer = sp.GetRequiredService<IRecurrenceMaterializer>();
await materializer.MaterializeAsync(); // up to HorizonDays (default 60)
```

Deactivating a rule stops future materialization; existing occurrences remain.

## License

Apache-2.0. See [LICENSE](./LICENSE).
