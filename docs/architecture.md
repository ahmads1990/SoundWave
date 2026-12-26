# Architecture

How SoundWave is put together today, and the rules that keep it that way.
For what the product can do, see [features.md](features.md). For planned work, see the [roadmap](../agent/ROADMAP.md).

## Overview

SoundWave is a **modular monolith**: one deployable API, one SQL Server database, and separate modules that own their code and tables. It keeps microservice-style boundaries without the cost of running many services.

```mermaid
flowchart LR
    Client["React client"] -->|"HTTP /api/v1"| API["SoundWave.API"]
    Client -->|"Presigned PUT (audio)"| S3["RustFS / S3"]

    subgraph Monolith["One process"]
        API --> Identity
        API --> Catalog
        API --> Playlist
    end

    Monolith --> SQL[("SQL Server")]
    Monolith --> Redis[("Redis")]
    Monolith <-->|"MassTransit"| MQ["RabbitMQ"]
    Monolith -->|"Images, HLS files"| S3
    S3 -->|"Bucket events"| MQ
```

Message consumers and Hangfire jobs run inside the API process. There is no separate worker.

## Modules

| Project | Owns | SQL schema | State |
|---|---|---|---|
| `SoundWave.API` | Startup, middleware, all EF migrations | — | Active |
| `SoundWave.SharedKernel` | Base types, storage, caching, email, messaging setup | `SharedKernel` | Active |
| `SoundWave.Identity` | Accounts, sign-in, tokens, profiles | `Auth` | Active |
| `SoundWave.Catalog` | Genres, artists, albums, tracks, audio processing | `Catalog` | Active |
| `SoundWave.Playlist` | Playlists, likes, library | `Playlist` | Active |
| `SoundWave.Streaming` | Playback, queue, play history | — | Empty project (Phase 2.4+) |
| `SoundWave.Social` | Following, posts, notifications | — | Empty project (Phase 3) |
| `SoundWave.Analytics` | Rollups and dashboards | — | Empty project (Phase 4) |

`SoundWave.Identity.Contracts` and `SoundWave.Catalog.Contracts` hold the integration events other modules may use.

### Boundary rules

1. A module may reference `SharedKernel` and another module's `.Contracts` project, **never the module itself**.
2. A module writes only to its own schema.
3. There are no foreign keys across schemas. Other modules' records are stored as plain `Guid` values.
4. Modules tell each other about changes through integration events.
5. The one exception for reads is a **lookup entity**: a read-only mapping of another module's table in a read context. Catalog uses `UserLookup` and `UserProfileLookup` to read names and emails from `Auth`. This couples Catalog to those columns, so keep lookups few and small.

No automated test enforces these rules yet.

## Inside a module

Code is organised by feature, not by layer. Each folder under `Features/` holds one use case: endpoint, request, command or query, handler and validator.

A request goes through these steps:

1. **Endpoint** (`IEndpoint`, Minimal API) handles the route and authorization.
2. **`ValidationFilter<T>`** runs FluentValidation on the request where the endpoint adds it.
3. **MediatR** sends the command or query to its handler, with `LoggingBehavior` around it.
4. **Handler** returns a `Result`. Expected failures are values, not exceptions.
5. **Endpoint** maps the result to a `SuccessResponse` or `FailureResponse`.

`GlobalExceptionHandlerMiddleware` catches unexpected errors and includes exception details only in Development.

**Reads and writes are separate.** Catalog and Playlist queries use a read context with no tracking that throws on save. Commands use the write context through repositories. Identity has a single context.

## Data

- **Migrations:** `AppDbContext` in `SoundWave.API` combines every module's mappings and owns all migrations. Modules never use it at runtime.
- **IDs:** `Guid.CreateVersion7()`, created in the app, so they sort by time.
- **Soft delete:** entities based on `BaseEntity` have a global `!IsDeleted` filter.
- **Audit fields:** created and updated values are set in `SaveChangesAsync`. Bulk updates with `ExecuteUpdateAsync` skip this.
- **Stored counts:** `TrackCount` and `FollowerCount` must change in the same transaction as the rows they count.

## Messaging

MassTransit runs over RabbitMQ with an EF Core **transactional outbox**. An event is saved in the same transaction as the business change and sent afterwards, so neither can be lost without the other.

The outbox tables live in the `SharedKernel` schema. `BaseModuleDbContext` moves pending outbox rows into the module's own context on save, which is what keeps them in one transaction.

| Event | Published by | Handled by |
|---|---|---|
| `UserRegisteredEvent` | Identity | Playlist: creates "Liked Songs" |
| `ArtistApplicationSubmittedEvent` | Catalog | Catalog: sends email |
| `ArtistApplicationApprovedEvent` | Catalog | Catalog: sends email. Identity: gives the user the Artist role |
| `ArtistApplicationRejectedEvent` | Catalog | Catalog: sends email |
| `TrackReadyForValidationEvent` | SharedKernel storage | Catalog: checks the audio and converts it to HLS |

Messages can arrive more than once, so **every consumer must be safe to run twice**.

## Audio upload and processing

```mermaid
sequenceDiagram
    actor Artist
    participant API
    participant S3 as RustFS / S3
    participant MQ as RabbitMQ
    participant Worker as Catalog consumer

    Artist->>API: Create track, request upload URL
    API-->>Artist: Presigned PUT URL
    Artist->>S3: Upload raw audio
    S3->>MQ: ObjectCreated
    MQ->>API: Mark PendingValidation, publish validation event
    API->>Worker: TrackReadyForValidationEvent
    Worker->>S3: Download raw audio
    Worker->>Worker: Check size and signature, run FFmpeg
    Worker->>S3: Upload segments, then playlists
    Worker->>Worker: Mark Available
```

**Statuses:** `PendingUpload` → `PendingValidation` → `Processing` → `Available` or `Failed`.

- **Output:** a full HLS stream and a 30-second preview, as AAC at 192 kbps in 6-second segments by default.
- **Storage:** each upload has its own folder, `audio/hls/{trackId}/{fileId}/`, so a new upload never mixes with an old one.
- **Bad audio** is marked `Failed` with a reason the artist can read. **Temporary errors** put the track back to `PendingValidation` and are retried a few times within a few minutes, then again every 30 to 45 minutes. After 10 of these rounds the track is marked `Failed`.
- **Two tracks are converted at once.** The rest wait in the `catalog-track-processing` queue.
- **This queue doesn't use the outbox**, which would keep a database transaction open during the whole conversion. The consumer saves its status in short steps instead and publishes no events.
- **Catalog updates `FileMetadata`** through `IFileMetadataRepository`, the shared way for modules to change file records.
- **Claiming a track is atomic**, so two consumers can't process it at once.
- **An album can't be published** until all its tracks are `Available`.

Three Hangfire jobs repair uploads that get stuck:

| Job | Default schedule | Purpose |
|---|---|---|
| `CleanupStaleUploads` | Daily at 03:00 | Expires abandoned uploads, rescues ones that did arrive |
| `ReconcileStaleValidations` | Every 15 minutes | Sends lost validation events again |
| `DetectStuckProcessingTracks` | Every 10 minutes | Retries tracks stuck in processing, or fails them after the last attempt |

Request-level detail: [single upload](single-track-upload-flow.md), [batch upload](batch-track-upload-flow.md).

Images are simpler: they go through the API, which checks them before storing them.

## Security

- **Sign-in:** BCrypt passwords, a short-lived JWT and a refresh token stored as a hash and replaced on each use.
- **Sign-out:** the JWT's ID is added to a Redis blacklist checked on each authenticated request. If Redis is down, the check **fails open**, so a revoked token works until it expires.
- **Lockout:** 5 failed sign-ins within 5 minutes lock the account for an hour. 10 within 12 hours lock it until someone unlocks it.
- **Roles:** Listener, Artist and Admin. Handlers also check ownership.
- **Uploads:** checked by extension, size and actual file content.

**Known gaps:** no rate limiting, and lockout is the only brute-force protection. See the roadmap's hardening items.

## Caching

Redis holds genres, album lists, new releases, artist profiles and public playlists, plus sign-in counters and one-time codes. Cached catalog lists have a version number in their key; changing the data raises the version, so old entries are ignored and expire.

## Testing

Module tests run against real SQL Server LocalDB databases, one per module. Each test runs in a transaction that is rolled back. Streaming, Social and Analytics only have placeholder tests.

## Diagrams

Interactive versions are in [docs/diagrams](diagrams/README.md).
