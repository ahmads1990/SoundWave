# SoundWave – Project Roadmap
> Spotify Clone · React + .NET 10 · Modular Monolith · CQRS + Vertical Slicing

---

## How to Read This Roadmap

Each phase is broken into **sub-phases** tagged with the module they touch.  
Finish one sub-phase fully (working code, passing tests) before moving to the next.  
Each phase begins with a **X.0 — Study** sub-phase covering the technologies used in that phase — complete it before writing production code for that phase.

**Module tags used throughout:**
`[Identity]` `[Catalog]` `[Streaming]` `[Playlist]` `[Social]` `[Analytics]` `[SharedKernel]` `[Frontend]`

---

## ✅ DONE
- [x] **Phase 1 — Foundation & Core Modules (COMPLETED)**
- [ ] **Phase 2 — Streaming Pipeline (IN PROGRESS)**
  - [x] **2.1 — Object Storage Abstraction & RustFS S3 Integration `[SharedKernel]`**
  - [x] **2.1.1 — Image Upload Services & Endpoints `[SharedKernel]` `[Identity]` `[Catalog]` `[Playlist]`**
  - [x] **2.2 — Track Upload `[Catalog]`**
  - [x] **2.2.5 — Batch Track Upload `[Catalog]`**
  - [x] **2.2.6 — Idempotency in BucketNotificationConsumer `[SharedKernel]`**
  - [x] **2.3 — FFmpeg Processing Consumer `[Catalog]`**

---

## Phase 1 — Foundation & Core Modules ✅ (COMPLETED)
> **Status:** 100% Completed & Verified (All 249 Unit & Integration Tests Passing)  
> **Goal:** Running API with auth, catalog browsing, and playlist management. No streaming yet.  
> **Technologies:** .NET 10, MSSQL, EF Core, MediatR, FluentValidation, Serilog, Redis, JWT, MassTransit + RabbitMQ  
> **File storage:** Completed via placeholder URLs; real file handling & streaming pipeline in Phase 2  
> **Frontend:** React + Vite shell with routing, layout, and Spotify dark theme  

---

## Phase 2 — Streaming Pipeline
> **Goal:** Upload audio, process via FFmpeg, stream HLS, record play events.  
> **New technologies:** RabbitMQ consumers, FFmpeg CLI via `System.Diagnostics.Process`, hls.js  
> **File storage:** Object Storage — RustFS (S3-compatible API) via official AWS S3 SDK for .NET (`AWSSDK.S3`), abstracted behind `IFileStorage`

---

### 2.0 — Study: Audio Processing & S3 Object Storage
> **Goal:** Understand HLS streaming and S3-compatible object storage patterns before building the pipeline.  
> **Architecture Vision:** See detailed architecture blueprints in [file_storage_vision.md](file:///c:/Users/Ahmad/Projects/SoundWave/agent/plans/file_storage_vision.md) and [phase_2_streaming_and_storage_guide.md](file:///c:/Users/Ahmad/Projects/SoundWave/agent/plans/phase_2_streaming_and_storage_guide.md).  
> **Output:** You can run FFmpeg locally, produce HLS segments, and interact with RustFS via the official AWS S3 SDK for .NET.

#### HLS + FFmpeg
| Topic | What to understand |
|---|---|
| What HLS is | `.m3u8` playlist + `.ts` segments — how a browser streams it |
| FFmpeg command for HLS | `ffmpeg -i input.mp3 -codec:a aac -hls_time 10 -hls_list_size 0 output.m3u8` |
| 30s preview | `-t 30` flag to cut the preview playlist |
| `System.Diagnostics.Process` | How .NET invokes FFmpeg CLI — capture exit code + stderr |
| hls.js | How the React frontend loads and plays `.m3u8` files |

**Practice exercise:** Run FFmpeg manually on an MP3 and produce HLS segments. Serve them with a simple static server and play them in the browser with hls.js. Understand the flow before building the consumer.

#### Object Storage Decision: RustFS via Official AWS S3 SDK for .NET
Instead of relying on local disk (`wwwroot/uploads`), SoundWave uses **Object Storage from Day 1** to maintain complete parity between development and production environments.

* **Engine:** **RustFS** — modern, high-performance, lightweight S3-compatible object storage written in 100% Rust (runs locally via Docker Compose).
* **Client SDK:** Official **AWS S3 SDK for .NET (`AWSSDK.S3`)**.
* **Configuration:** Connected to RustFS using custom `ServiceURL` (e.g. `http://localhost:9000`) and `ForcePathStyle = true`.
* **Abstraction:** Domain & Application layers interact strictly via the `IFileStorage` abstraction in `SharedKernel`.

```
RustFS S3 Bucket: soundwave-storage/
  images/
    avatars/{userId}.webp
    banners/{userId}.webp
    covers/albums/{albumId}.webp
    covers/playlists/{playlistId}.webp
  raw-audio/
    {trackId}.{ext}                <- uploaded master audio
  hls/
    {trackId}/
      master.m3u8                  <- HLS master playlist
      preview.m3u8                 <- 30s preview playlist
      segments/
        seg_000.ts
        seg_001.ts
```

**Key Benefits over Local Disk:**
1. **Production Parity:** Development uses the exact same S3 API calls, multi-part uploads, pre-signed URLs, and bucket lifecycle policies as AWS S3 or Cloudflare R2 in production.
2. **Stateless App Nodes:** The API server remains stateless — no local disk sync or shared volume mounts required.
3. **Decoupled Delivery:** Media can be streamed through the API or directly offloaded via pre-signed URLs / CDN edge caches.

---

### 2.1 — Object Storage Abstraction & RustFS S3 Integration `[SharedKernel]` ✅
**Goal:** Establish enterprise-grade S3-compatible object storage infrastructure using RustFS and AWS S3 SDK for .NET, decoupled with `FileMetadata` lifecycle management, automated bucket initialization, and Hangfire maintenance jobs.

- [x] Define `IObjectStorageService` in SharedKernel: pre-signed PUT/GET URLs, stream and byte array upload overloads, `ExistsAsync`, `DeleteAsync`, and decoupled metadata dictionary
- [x] Configure Docker Compose service for **RustFS** (`soundwave-rustfs` container, `soundwave_rustfs_data` volume on port 9000/9001) alongside `soundwave-redis`, `soundwave-rabbitmq`, and `soundwave-seq`
- [x] Add official AWS SDK `AWSSDK.S3` to `SoundWave.SharedKernel`
- [x] Configure `ObjectStorage` and root-level `Jobs` sections in `appsettings.json` and `appsettings.example.json` (`ServiceURL`, `Username`, `Password`, `BucketName = soundwave-storage`, `ForcePathStyle`, `Lifecycle`, `Notifications`)
- [x] Implement `ObjectStorageService : IObjectStorageService` using `IAmazonS3`
- [x] Implement `ObjectStorageConfigurator` hosted service ensuring `soundwave-storage` exists, configuring public read policy for `public/*`, lifecycle rules for `status=expired`, and AMQP event notifications
- [x] Partition S3 keys cleanly via `StorageKeyGenerator` under `public/images/avatars/`, `public/images/covers/`, `audio/raw/`, and `audio/hls/`
- [x] Implement `FileMetadata` domain entity + EF Core mapping in `SharedKernel` schema (`20261004172617_AddFileMetadataTable`) + `IFileMetadataRepository`
- [x] Implement Hangfire recurring jobs `CleanupStaleUploadsJob` (purging abandoned uploads) and `ReconcileStaleValidationsJob` (reconciling stuck validations with `StaleTimeoutMinutes = 30`)
- [x] Implement `BucketNotificationConsumer` MassTransit consumer for S3 object creation notifications
- [x] xUnit tests for `FileMetadataTests` and `StorageKeyGeneratorTests` (all 262 solution tests passing)

---

### 2.1.1 — Image Upload Services & Endpoints `[SharedKernel]` `[Identity]` `[Catalog]` `[Playlist]` ✅
**Features:** Dedicated image upload endpoints for user avatars, profile banners, album cover art, and playlist covers using `IFileStorage` (RustFS S3 bucket).  
**Validation:** Image file size limits (max 5MB), allowed extensions (`.jpg`, `.jpeg`, `.png`, `.webp`), magic byte validation.

- [x] `UploadProfilePictureCommand` `[Identity]` → `POST /api/v1/identity/users/me/avatar` (updates `UserProfile.ProfilePicUrl`)
- [x] `UploadProfileBannerCommand` `[Identity]` → `POST /api/v1/identity/users/me/banner` (updates `UserProfile.CoverImageUrl`)
- [x] `UploadAlbumCoverCommand` `[Artist]` `[Catalog]` → `POST /api/v1/catalog/albums/{albumId}/cover` (updates `Album.CoverImageUrl`)
- [x] `UploadPlaylistCoverCommand` `[Listener]` `[Playlist]` → `POST /api/v1/playlists/{playlistId}/cover` (updates `Playlist.CoverImageUrl`)
- [x] Image validation helper / filters (MIME type + header magic bytes check via `FileMetadataValidator` & `Mime-Detective`)
- [x] xUnit tests for image uploads and validation (all 289 solution tests passing)

---

### 2.2 — Track Upload `[Catalog]` ✅
**Features:** Artist uploads raw audio file strictly via Presigned S3 PUT URL (no direct multipart uploads through API nodes)  
**Tables:** `Catalog.Tracks`, `Catalog.TrackFiles` (Status=Pending), `SharedKernel.FileMetadata`

- [x] `TrackUploadedIntegrationEvent` in `SoundWave.Catalog.Contracts`
- [x] `GetTrackUploadUrlCommand` `[Artist]` → validate size & extension → register `FileMetadata` (PendingUpload) → generate presigned S3 PUT URL (`audio/raw/{trackId:N}.{ext}`)
- [x] S3 bucket notifications (`ObjectCreated`) via `BucketNotificationConsumer` trigger audio verification and status transitions
- [x] Strict Stateless Rule: Direct track audio upload through API nodes prohibited; all audio files stream directly to S3
- [x] `GetTrackStatusQuery` → return `TrackFiles.Status`, `FailureReason`, `ProcessingStartedAt`
- [x] Validation: max 50MB, allowed audio formats (mp3/flac/aac/wav/ogg)
- [x] xUnit tests for upload flows and status query (all test suites passing)

---

### 2.2.5 — Batch Track Upload `[Catalog]` ✅
**Features:** Batch track creation with presigned upload URLs and multi-track upload UI  
**Tables:** `Catalog.Tracks`, `Catalog.TrackFiles`

- [x] `BatchCreateTracksCommand` `[Artist]` → sequential track creation in one EF transaction → generate presigned upload URLs for each track
- [x] Validation: validate album ownership, track metadata, and file attributes across batch items
- [x] xUnit tests for batch track creation and validation (13 unit and integration tests passing)
- [x] Frontend batch audio upload modal with drag-and-drop & per-track progress tracking (`BatchTrackUploadModal`)

---

### 2.2.6 — Idempotency in BucketNotificationConsumer `[SharedKernel]` ✅
**Features:** Enterprise-grade idempotency, deduplication, and out-of-order event resilience for S3/RustFS bucket notifications  
**Components:** `BucketNotificationConsumer`, `FileMetadata`, RabbitMQ message deduplication

- [x] Idempotency guard for `ObjectCreated`: verify matching `ETag` and status state-machine transitions (`PendingUpload` → `PendingValidation`) to prevent duplicate validation events
- [x] At-least-once AMQP deduplication: handle re-delivered or concurrent S3 notification records without redundant downstream publishes
- [x] Out-of-order & stale event resilience: ignore older object creations if newer object version or deletion already processed
- [x] Idempotent `ObjectRemoved` handler: gracefully no-op when `FileMetadata` is already removed or missing
- [x] xUnit test suite for `BucketNotificationConsumer`: duplicate event replays, concurrent event processing, and status transition idempotency (all tests passing)

---

### 2.3 — FFmpeg Processing Consumer `[Catalog]` ✅
**Features:** Consume `TrackReadyForValidationEvent`, convert the audio with FFmpeg, update track status  
**Tables:** `Catalog.TrackFiles` (Status → Available or Failed, `ProcessingAttempts`), `SharedKernel.FileMetadata`

- [x] RabbitMQ consumer on queue `catalog-track-processing`, two tracks at a time, without the outbox transaction
- [x] Download the raw file through `IObjectStorageService` to a temporary folder, and check its size and signature
- [x] Create the full stream and the 30-second preview in one FFmpeg run (AAC 192 kbps, 6-second segments)
- [x] Check the finished stream, because FFmpeg reports success on some corrupt files
- [x] Upload HLS files to `audio/hls/{trackId}/{fileId}/`, playlists last
- [x] Clean up temporary files
- [x] On success: `Available`, playlist paths and real duration. The raw file is kept
- [x] On bad audio: `Failed` with a readable reason. FFmpeg output goes to the logs only
- [x] On temporary errors: back to `PendingValidation`, then `Failed` after 10 rounds of retries
- [x] `DetectStuckProcessingTracksJob` retries tracks stuck in `Processing`
- [ ] Emit `TrackReadyEvent` *(deferred until something consumes it, such as search in Phase 5)*

---

### 2.4 — HLS Streaming Endpoints `[Streaming]`
**Features:** Serve HLS playlist, record play events  
**Tables:** `Streaming.PlayHistory`  
**Redis:** `play_count:{trackId}`, `playback_pos:{userId}:{trackId}`

- [ ] `GET /stream/{trackId}/playlist.m3u8` → 404 if Status != Ready, serve full playlist for auth users, preview for guests (streamed from RustFS via `IFileStorage` or redirected via pre-signed S3 URL)
- [ ] `GET /stream/{trackId}/{segment}.ts` → stream segment chunks from RustFS via `IFileStorage`
- [ ] Play event recorded on first segment request (debounced — not per segment)
- [ ] `RecordPlayCommand` → insert `Streaming.PlayHistory` → write `OutboxMessage` (PlaybackRecorded) → Redis INCR `play_count:{trackId}`
- [ ] Play count flush `BackgroundService` → every 5 min → flush Redis counters to `Catalog.Tracks.PlayCount`
- [ ] Save/restore playback position via Redis `playback_pos:{userId}:{trackId}`
- [ ] `GetResumePositionQuery` → return Redis position or 0

---

### 2.5 — Queue & Playback Session `[Streaming]`
**Features:** Queue management, shuffle, repeat, persist queue  
**Tables:** `Streaming.QueueSessions`  
**Redis:** `queue:{userId}`

- [ ] `UpdateQueueCommand` → write to Redis (fast) → sync to `QueueSessions` DB periodically
- [ ] `GetQueueQuery` → read from Redis, fall back to DB on cache miss
- [ ] Queue session includes: current track, position, shuffle flag, repeat mode, context

---

### 2.6 — Frontend: Player `[Frontend]`
**Technologies:** hls.js, React Context + useReducer

- [ ] Wire hls.js into player context
- [ ] Load `.m3u8` on play
- [ ] Play / pause / seek / volume controls
- [ ] Progress bar with scrubbing
- [ ] Skip next / previous (> 3s into track → restart; < 3s → go back)
- [ ] Shuffle and repeat mode buttons (Off / Repeat All / Repeat One)
- [ ] Now playing bar — persistent bottom bar across all pages
- [ ] Queue drawer UI
- [ ] Poll `GET /tracks/{id}/status` after upload to enable play button when Ready

---

### 2.7 — Multiple Audio Qualities `[Catalog]` `[Streaming]` `[Frontend]`
**Goal:** Offer each track in several qualities, so the player can switch when the connection changes. Start after a real song plays with the current single quality (2.4 and the basic player in 2.6).  
**Qualities:** AAC at 96, 160 and 320 kbps. The guest preview keeps one quality.

- [ ] Convert each upload to all qualities in the same FFmpeg run, with segments cut at the same points
- [ ] Skip qualities above the bitrate of the uploaded file, but always create at least one
- [ ] Store each quality in its own folder, plus a `master.m3u8` that lists them, uploaded last
- [ ] Return the list of qualities from the existing playlist address, and add an endpoint for the playlist of one quality
- [ ] Apply the same access rules and temporary links to every quality
- [ ] Convert existing tracks again from their raw files
- [ ] Quality setting in the player: Auto, Low, Normal, High
- [ ] xUnit tests

---

## Phase 3 — Social & Notifications
> **Goal:** Following system, artist posts, notification bell, home feed, collaborative playlists.  
> **New technologies:** SignalR (`NotificationHub`), RabbitMQ fan-out consumers for notifications  
> **Tables:** All `Social.*` tables, including `Social.Notifications` and `Social.NotificationPreferences`  
> **Notification Ownership:** Social module owns in-app notifications (bell icon, read/unread, SignalR push, user preferences). Transactional emails remain in each source module via SharedKernel's `IEmailService`. If notification complexity outgrows Social, extract to a dedicated module. See [`notification_vision.md`](file:///c:/Users/Ahmad/Projects/SoundWave/agent/plans/notification_vision.md) for architectural reference.

---

### 3.1 — Following System `[Social]`
**Features:** Follow/unfollow artists and users  
**Tables:** `Social.ArtistFollows`, `Social.UserFollows`

- [ ] `FollowArtistCommand` → insert `ArtistFollows` → increment `Catalog.Artists.FollowerCount` (cross-module, app enforces) → write `OutboxMessage` (UserFollowedArtist)
- [ ] `UnfollowArtistCommand` → delete + decrement
- [ ] `FollowUserCommand` / `UnfollowUserCommand` → update both follower/following counts on `Identity.Users`
- [ ] `GetFollowersQuery` / `GetFollowingQuery` → paginated lists
- [ ] xUnit tests

---

### 3.2 — Artist Posts `[Social]`
**Features:** Artist publishes update post, followers see it  
**Tables:** `Social.ArtistPosts`

- [ ] `CreateArtistPostCommand` `[Artist]` → insert `Social.ArtistPosts` → write `OutboxMessage` (ArtistPublishedPost)
- [ ] Consumer: batch insert `Social.Notifications` for all followers
- [ ] `GetArtistPostsQuery` → paginated by artist
- [ ] `DeleteArtistPostCommand` → soft delete
- [ ] xUnit tests

---

### 3.3 — Home Feed `[Social]` `[Frontend]`
**Features:** Aggregated feed — new releases, artist posts, recently played

- [ ] `GetHomeFeedQuery` → join `ArtistFollows` + `ArtistPosts` + new `Catalog.Albums` from followed artists + last 5 from `Streaming.PlayHistory`
- [ ] Frontend home page rendering feed cards

---

### 3.4 — Collaborative Playlists `[Playlist]`
**Features:** Owner invites collaborators, collaborators can edit  
**Tables:** `Playlist.PlaylistCollaborators`

- [ ] `InviteCollaboratorCommand` → insert `PlaylistCollaborators` → write `OutboxMessage` (CollabInvite)
- [ ] `RemoveCollaboratorCommand`
- [ ] `AddTrackToPlaylistCommand` now checks ownership OR collaborator permission
- [ ] xUnit tests

---

## Phase 4 — Analytics
> **Goal:** Artist dashboard, user personal stats, admin platform dashboard.  
> **New technologies:** .NET `BackgroundService` nightly Worker  
> **Tables:** All `Analytics.*` tables

---

### 4.1 — Analytics Rollup Worker `[Analytics]`
**Features:** Nightly aggregation from PlayHistory into all stats tables

- [ ] `AnalyticsRollupWorker` — `BackgroundService` runs nightly
- [ ] Reads `Streaming.PlayHistory` for yesterday
- [ ] Upserts `Analytics.DailyTrackStats` per track
- [ ] Upserts `Analytics.DailyArtistStats` per artist
- [ ] Upserts `Analytics.MonthlyUserStats` per user
- [ ] Upserts `Analytics.PlatformDailyStats` for yesterday
- [ ] Serilog logs duration + rows processed

---

### 4.2 — Artist Dashboard `[Analytics]` `[Frontend]`
**Features:** Stream chart, top tracks, unique listeners, follower trend

- [ ] `GetArtistDashboardQuery` → reads `DailyTrackStats` + `DailyArtistStats`
- [ ] `GetArtistTopTracksQuery` → `DailyTrackStats` grouped by `TrackId`, date range param
- [ ] `GetFollowerTrendQuery` → `FollowerGained - FollowerLost` per day from `DailyArtistStats`
- [ ] Frontend: line charts, top tracks list

---

### 4.3 — User Listening Stats `[Analytics]` `[Frontend]`
**Features:** Top tracks, top artists, total listen time, Wrapped equivalent

- [ ] `GetUserMonthlyStatsQuery` → reads `MonthlyUserStats` for current month
- [ ] `GetUserWrappedQuery` → aggregate all 12 `MonthlyUserStats` rows for a given year
- [ ] Frontend: stats page, yearly Wrapped reveal

---

### 4.4 — Admin Dashboard `[Analytics]` `[SharedKernel]` `[Frontend]`
**Features:** DAU chart, top charts, upload health, audit log viewer, user/artist management

- [ ] `GetPlatformStatsQuery` `[Admin]` → reads `PlatformDailyStats`
- [ ] `GetTopChartsQuery` → `Catalog.Tracks` ordered by `PlayCount DESC`
- [ ] `GetAuditLogsQuery` `[Admin]` → paginated `SharedKernel.AuditLogs`
- [ ] `GetAllUsersQuery` / `GetAllArtistsQuery` `[Admin]` → paginated with filters
- [ ] `LockUserCommand` / `UnlockUserCommand` `[Admin]` → update + bulk revoke refresh tokens + write `AuditLogs`
- [ ] Frontend: admin panel pages

---

## Phase 5 — Search & Discovery
> **Goal:** Full-text search via ElasticSearch, semantic search and recommendations via Qdrant.  
> **New technologies:** ElasticSearch 8 (`Elastic.Clients.Elasticsearch`), Qdrant (.NET SDK)  
> **Add to Docker Compose:** ElasticSearch + Qdrant containers

---

### 5.1 — ElasticSearch Setup & Indexing `[Catalog]`
**Features:** Index tracks when TrackReady fires, index artists when ArtistApproved fires

- [ ] RabbitMQ consumer on `catalog.search` queue (subscribes to `TrackReady` routing key)
- [ ] Index document: trackId, title, artistNames, albumTitle, genres, moods, duration, isExplicit, releaseYear
- [ ] Consumer on `catalog.artist.index` (subscribes to `ArtistApproved`)
- [ ] Re-index on track metadata edit
- [ ] Remove from index on soft delete

---

### 5.2 — Search Endpoints `[Catalog]` `[Frontend]`
**Features:** Full-text search, filters, autocomplete, recent searches  
**Tables:** `Streaming.SearchHistory`  
**Redis:** `autocomplete:{prefix}` TTL 5 min

- [ ] `SearchQuery` → ES query with filters (genre, mood, year range, explicit, duration)
- [ ] `AutocompleteQuery` → ES prefix query, Redis cached per prefix
- [ ] `SaveSearchHistoryCommand` → insert `SearchHistory` (delete oldest if > 50 rows)
- [ ] `GetRecentSearchesQuery` → last 10 from `SearchHistory`
- [ ] Frontend: search bar with autocomplete dropdown, results page with filter panel

---

### 5.3 — Qdrant Setup & Embeddings `[Catalog]`
**Features:** Store track vectors for semantic search and recommendations

- [ ] RabbitMQ consumer on `catalog.embeddings` queue (subscribes to `TrackReady`)
- [ ] Generate embedding vector from genre/mood tags + metadata
- [ ] Upsert into Qdrant collection `tracks` with payload `{ trackId, artistId, genreIds }`
- [ ] Feed `Streaming.PlayHistory` signals (liked = positive, skipped = negative) into user vectors periodically via Worker

---

### 5.4 — Recommendation Endpoints `[Catalog]` `[Frontend]`
**Features:** Sounds like this, Recommended for you, Because you liked X

- [ ] `GetSimilarTracksQuery` → Qdrant nearest neighbours on track vector
- [ ] `GetRecommendedForUserQuery` → Qdrant nearest neighbours on user behaviour vector
- [ ] `GetBecauseYouLikedQuery` → given a liked track, find similar via Qdrant
- [ ] Frontend: recommendation rows on home page and track pages

---

## Phase 6 — Polish & Production Readiness
> **Goal:** Everything works end-to-end, tested, secure, ready to deploy.  
> **New technologies:** OpenTelemetry (.NET SDK), Prometheus, Grafana, ASP.NET Core Health Checks, Testcontainers  
> **Add to Docker Compose:** Prometheus (`soundwave-prometheus`) + Grafana (`soundwave-grafana`) containers

### 6.1 — Testing Pass
- [ ] Integration tests with Testcontainers (real MSSQL container)
- [ ] 80%+ coverage on all Application layer handlers
- [ ] FluentValidation tests for every command validator
- [ ] RabbitMQ consumer tests (mock channel, test message handling logic)

### 6.2 — Security Hardening
- [ ] MIME type + magic byte validation on file uploads
- [ ] Stricter rate limiting on auth endpoints
- [ ] HTTPS enforced
- [ ] CORS locked to frontend origin only
- [ ] No stack traces in production error responses

### 6.3 — Observability, Monitoring & Health Checks `[SharedKernel]`


- [ ] **Health Checks Infrastructure**:
  - [ ] ASP.NET Core Health Checks (`Microsoft.Extensions.Diagnostics.HealthChecks`) covering all services: MSSQL (`SoundWaveDbContext`s), Redis cache & distributed locks, RabbitMQ connection & broker health, RustFS S3 object storage bucket reachability, ElasticSearch, and Qdrant
  - [ ] Liveness probe endpoint `/health/live` (basic process up-check) and Readiness probe endpoint `/health/ready` (comprehensive dependency verification for orchestrators/reverse proxies)
  - [ ] Structured JSON output formatter reporting overall status, per-dependency health, latency/duration, and error messages
  - [ ] Health check UI dashboard (`AspNetCore.HealthChecks.UI`) or endpoint integration for operational visibility
- [ ] **Prometheus Metrics Collection**:
  - [ ] OpenTelemetry Metrics (.NET `MeterProvider`) with Prometheus exporter (`OpenTelemetry.Exporter.Prometheus.AspNetCore`) exposing `/metrics`
  - [ ] Default runtime & ASP.NET Core metrics (CPU, GC memory, threadpool, active connections, HTTP request duration/throughput/status codes)
  - [ ] Custom domain & infrastructure metrics:
    - `soundwave_audio_transcode_duration_seconds` (histogram) — FFmpeg processing time per track
    - `soundwave_audio_transcode_total` (counter, labelled by status: success/failed)
    - `soundwave_audio_active_streams` (gauge) — concurrent HLS audio streams
    - `soundwave_rabbitmq_messages_processed_total` (counter, labelled by queue/consumer, status)
    - `soundwave_rabbitmq_message_duration_seconds` (histogram per consumer)
    - `soundwave_redis_operations_total` (counter, labelled by operation: hit/miss/set)
  - [ ] Docker Compose service for Prometheus (`soundwave-prometheus`) with scrape configurations targeting the SoundWave API
- [ ] **Grafana Visualization & Dashboards**:
  - [ ] Docker Compose service for Grafana (`soundwave-grafana`) with pre-provisioned Prometheus data source
  - [ ] Pre-built provisioned dashboards:
    - **API Performance & Traffic**: Request rates, latency heatmaps/percentiles (p50, p95, p99), HTTP 4xx/5xx error rates
    - **Streaming & Transcode Pipeline**: Transcoding duration, queue lag, HLS segment egress rates, transcode error rates
    - **Infrastructure & Dependencies**: MSSQL query execution latencies, Redis hit/miss rates and memory usage, RabbitMQ queue depths and consumer processing throughput
- [ ] **OpenTelemetry Distributed Tracing & Instrumentation**:
  - [ ] OpenTelemetry .NET SDK with automatic instrumentation for ASP.NET Core, `HttpClient`, EF Core, and StackExchange.Redis
  - [ ] W3C `traceparent` context propagation across HTTP boundaries and RabbitMQ message headers
  - [ ] Custom `ActivitySource` instrumentation for domain workflows: audio upload, FFmpeg transcode pipeline, HLS packaging, and batch track operations
  - [ ] OTLP exporter support (targeting OpenTelemetry Collector / Jaeger / Grafana Tempo)
- [ ] **Structured Logging Integration**:
  - [ ] Serilog enrichers: `TraceId`, `SpanId`, `UserId`, `TrackId`, `CorrelationId` on every relevant log entry for seamless log-to-trace correlation
  - [ ] Slow query logging in EF Core (log queries > 500ms)
  


### 6.4 — Frontend Polish
- [ ] Responsive layout
- [ ] Loading skeletons on all async data
- [ ] Error boundaries
- [ ] Empty states
- [ ] Toast notifications for async actions (upload submitted, track processing complete, etc.)

#### Remaining Frontend De-Mocking & Dead UI Cleanup
- [ ] **`client/src/contexts/PlayerContext.tsx`:** Remove `DEMO_TRACKS` (`Midnight Echoes` / `Luna Waves`, `Electric Dreams` / `Solar Pulse`, `Velvet Sky` / `Astral Drift` + Unsplash covers), initialize `currentTrack = null` and `queue = []`, and wire `toggleLikeTrack` to `playlistService.likeTrack` / `unlikeTrack` (currently in-memory only).
- [ ] **`client/src/pages/Search/SearchPage.tsx`:** Remove `DEFAULT_GENRE_TILES` (12 hardcoded genres + Unsplash fallback URLs) and hardcoded `?q=` search results (`Luna Waves` / `Echoes of the Night Vol. 1–4`); wire interim real search against `catalogService.listAlbums`, `playlistService.getPublicPlaylists`, and `catalogService.getGenres` until Phase 5 ElasticSearch.
- [ ] **`client/src/pages/Auth/RegisterPage.tsx`:** Replace hardcoded 10-item `COUNTRY_OPTIONS` list with a real `GET /v1/auth/countries` endpoint in `SoundWave.Identity`.
- [ ] **`client/src/components/layout/TopBar.tsx`:** Fix `"Artist Studio"` link (`/profile` → `/studio`), remove duplicate `"Settings"` link to `/profile`, and hide/disable unimplemented `Bell` notifications button until Phase 3 Social notifications exist.
- [ ] **`client/src/components/layout/PlayerBar.tsx` & `client/src/App.tsx`:** Fix track title link (`/track/${currentTrack.id}` currently routes to `PlaylistDetailPage` in `App.tsx`) to navigate to `/album/${currentTrack.albumId}` when present, and hide/remove non-functional auxiliary buttons (`Lyrics`, `Queue`, `Connect to a device`, `Full screen`) until wired in Phase 2.6+.
- [ ] **`client/src/pages/Profile/ProfilePage.tsx`:** Replace static marketing labels (`"Verified Account"`, `"HiFi Lossless Audio"`, `"RustFS / S3 Compatible"`) with real user/account fields or remove static cards.
- [ ] **`client/src/pages/Auth/LoginPage.tsx` *(dev-only)*:** Decide whether to keep or remove `DEMO_ACCOUNTS` quick-fill buttons (already stripped in production via `import.meta.env.DEV`).
- [ ] **`client/src/pages/Playlist/PlaylistDetailPage.tsx` *(cross-module hydration)*:** Hydrate playlist/liked track rows with real title, artist, cover, and duration from `Catalog` (currently renders raw `trackId` GUIDs because `PlaylistDetailDto` only stores `TrackId`/`Position`).

### 6.5 — Production Object Storage & CDN Hardening
- [ ] Swap RustFS endpoint configuration to AWS S3 or Cloudflare R2 in production `appsettings.json` (zero code changes due to `AWSSDK.S3` & `IFileStorage`)
- [ ] Configure CloudFront / Cloudflare CDN edge caching for HLS audio segments and images
- [ ] Pre-signed URL generation and expiry policies for direct CDN offloading

---

## 💡 Backlog & Future Enhancements (Post-MVP)

### 🎧 Audio & Streaming Enhancements
- [ ] **Waveform Extraction**: Pre-calculate audio amplitude peaks during FFmpeg transcode (JSON/SVG) for rich visual scrubbers.
- [ ] **Audio Normalization**: EBU R128 / ReplayGain loudness normalization across all tracks.
- [ ] **Lossless / Hi-Fi Tier**: Support FLAC audio pass-through streaming for premium subscribers.
- [ ] **Synced Lyrics**: LRC parsing and time-synced real-time line highlighting during playback.
- [ ] **Zero-Loss Atomic Swap Audio Replacement `[Catalog]` `[SharedKernel]` `[Frontend]`** *(Deferred — implement after Phase 2.3/2.4)*: Allow artists to re-upload/replace audio on an already-`Available` track without breaking live playback until transcoding succeeds.
  - **1:N `TrackFiles` + Active Pointer**: Move `TrackFile` PK to `Id` (`Guid.CreateVersion7()`), keep 1:N `Track.TrackFiles` (`OnDelete(Cascade)`), and add `Track.ActiveTrackFileId` (`OnDelete(NoAction)`, filtered unique index) pointing to the live `Available` row (with SQL migration backfill for existing `TrackFiles.Id` and `Tracks.ActiveTrackFileId`).
  - **Versioned HLS/Waveform Prefixes**: Partition output keys by `(trackId, fileId)` (`audio/hls/{trackId:N}/{fileId:N}/...`) and add paginated `IObjectStorageService.DeletePrefixAsync` so the old version remains playable during transcode and is deleted only after atomic swap.
  - **Upload, Publish & Cleanup Guards**: Reject new uploads with `409 Conflict` (`TrackProcessingInProgress`) while an attempt is `Processing`; strictly block `PublishAlbum` while any unresolved non-active replacement row exists (paired with `DELETE v1/catalog/tracks/{trackId}/audio/pending-upload` cancel endpoint); publish `FileUploadAbandonedEvent` from `CleanupStaleUploadsJob` to soft-delete abandoned replacements without affecting `ActiveTrackFile`.
  - **API Response Cleanup**: Remove internal S3 paths (`HlsPlaylistPath`, `PreviewPlaylistPath`) from `TrackStatusResponse` and expose pending replacement status separately.

### 🌐 Social & Real-time Experiences
- [ ] **Jam Sessions / Group Listening**: Synchronized real-time listening rooms with friends via WebSockets/SignalR.
- [ ] **Offline Mode / PWA**: Encrypted HLS segment caching in IndexedDB for offline listening on mobile/desktop PWA.
- [ ] **Artist Monetization & Tipping**: Direct artist tips and exclusive subscriber tracks.

### 🤖 AI & Discovery Innovations
- [ ] **Audio Fingerprinting**: Chromaprint / AcoustID integration during validation to prevent duplicate tracks and copyright abuse.
- [ ] **Dynamic AI DJ / Radio**: Infinite auto-playing radio stations tailored via Qdrant vector shifts and listening history.

### 🛡️ Infrastructure & Storage
- [ ] **Cloudflare R2 & CDN Edge Caching**: Offload HLS segment delivery directly to global CDN edge caches.
- [ ] **Bucket-Level Automated Lifecycle Rules**: Auto-delete expired scratch files and orphaned uploads after 24h at the S3 bucket level.
- [ ] **Distributed Locks**: Redlock implementation for cross-node audio processing concurrency.

### ⚡ API Performance & Security Hardening
- [ ] **Rate Limiting**: Implement ASP.NET Core rate limiting partitioners (IP-based, user-based, and endpoint-specific tiers for auth/media).
- [ ] **Response Compression**: Add Brotli / Gzip response compression middleware for API responses.
- [ ] **CORS Configuration**: Configure strict origin/headers/methods CORS policies locked down per deployment environment.
- [ ] **Per-Endpoint Request Size Limits**: Enforce granular request body limits (e.g. 5MB) on image upload endpoints.

### 🧹 Codebase Cleanup & Style
- [ ] **`Constants.cs` & DbContext Regions**: Add `#region` blocks for each major constant section in `Constants.cs` and for external lookups (and other logical groups) in `*DbContext` / `*ReadDbContext` classes across modules.
- [ ] **Remove External Table Magic Strings in DbContexts**: Replace hardcoded external table and schema string literals (e.g. `ToTable("Tracks", ...)`, `ToTable("Users", "Auth")`) in lookup mappings with centralized constants.
- [ ] **Explicit Class Naming Audit**: Rename vague classes (such as `PlaylistLinkWriter`) to include an explicit role suffix (`Service`, `Helper`, etc.) and clearly describe what they operate on and where.
- [ ] **Move Lookups Outside `Data/Entities/`**: Move cross-module read-only lookup folders out of `Data/Entities/Lookups/` into `Data/Lookups/` across modules (`Catalog`, `Streaming`) so read-only lookups stay separate from owned domain entities.
- [ ] **Remove / Optimize Stored S3 Keys in Database**: Review and eliminate redundant S3 object key columns stored in SQL tables (such as deterministic keys like `HlsPlaylistPath`, `PreviewPlaylistPath`, or image paths that can be derived via `StorageKeyGenerator` from IDs or stored more compactly).

---

## Technology Decision Summary

| Concern | Technology | Notes |
|---|---|---|
| Backend framework | .NET 10 Web API | Minimal APIs |
| Frontend | React + Vite | |
| Primary database | MSSQL | Built: Auth, Catalog, Playlist, SharedKernel. Planned: Streaming, Social, Analytics |
| ORM | EF Core 10 | Write context per module, plus a read context in Catalog and Playlist. `AppDbContext` owns migrations. Fluent API only |
| ID strategy | `Guid.CreateVersion7()` | Sequential GUIDs — no fragmentation, generated in app before DB insert |
| Cross-schema FKs | None | Plain `Guid` properties, application enforces consistency |
| CQRS | MediatR | Commands mutate state, queries use no-tracking read contexts and return DTOs |
| Validation | FluentValidation | `ValidationFilter<T>` endpoint filter, added per endpoint |
| Error handling | Result\<T\> pattern | No business exceptions — errors returned as values |
| Auth | Custom JWT | Access token (1 hour in the example config) + 7 day rotating refresh token, BCrypt passwords |
| Caching / sessions | Redis (StackExchange.Redis) | Built: caching, token blacklist, lockout counters, OTPs. Planned: play counts, queue, positions, rate limiting |
| Event bus | MassTransit over RabbitMQ | Events shared across modules live in `.Contracts` projects |
| Outbox | `SharedKernel.OutboxMessages` table | MassTransit EF Core outbox: written in same transaction as business data, MassTransit delivers |
| Audio processing | FFmpeg CLI | `System.Diagnostics.Process`, outputs HLS segments |
| Audio streaming | HLS (.m3u8 + .ts) | hls.js on frontend, streamed or pre-signed URLs from RustFS S3 |
| File storage (dev & local) | Object Storage (RustFS) | S3-compatible object storage via official `AWSSDK.S3` .NET SDK, `IObjectStorageService` abstraction |
| File storage (prod) | AWS S3 / Cloudflare R2 | Same `AWSSDK.S3` client configuration swap (ServiceURL & credentials) — zero code changes |
| Full-text search | ElasticSearch 8 | Phase 5 — never use MSSQL LIKE queries for search |
| Semantic search | Qdrant | Phase 5 — track embeddings + user behaviour vectors for recommendations |
| Logging | Serilog + Seq | Structured JSON, correlation IDs, Seq UI for dev debugging |
| Distributed Tracing | OpenTelemetry | Planned (Phase 6.3). OpenTelemetry .NET SDK (`ActivitySource`), W3C traceparent propagation (HTTP, RabbitMQ), OTLP exporter |
| Metrics & Monitoring | Prometheus + OpenTelemetry | Planned (Phase 6.3). OpenTelemetry Metrics with Prometheus exporter on `/metrics`, runtime & custom domain metrics (transcoding, streaming, queues) |
| Visualization & Dashboards | Grafana | Planned (Phase 6.3). Pre-provisioned dashboards for API throughput/latency, streaming pipeline, Redis, RabbitMQ |
| Health Checks | ASP.NET Core Health Checks | Planned (Phase 6.3). `/health/live` and `/health/ready` endpoints covering MSSQL, Redis, RabbitMQ, RustFS S3, ES, Qdrant |
| Testing | xUnit + Moq | Integration tests on SQL Server LocalDB with transaction rollback, plus unit tests |
| Background jobs | Hangfire | Built: email sending, stale upload cleanup, validation reconciliation, stuck track detector. Planned: play count flush, analytics rollup |
| Soft delete | EF Core global filter | `HasQueryFilter(e => !e.IsDeleted)` on all `BaseEntity` types |
| Admin audit trail | `SharedKernel.AuditLogs` table | Planned, not built. Admin actions only — completely separate from Serilog runtime logs |
| Architecture | Modular Monolith + Vertical Slicing | One project per module, one folder per feature/use case |

---

## Quick Reference — What Goes Where

```
You want to...                              You touch...
────────────────────────────────────────────────────────────────
Add a new feature                       →  New folder in the module: Command + Handler + Validator + Tests
Add a new DB table                      →  New entity + IEntityTypeConfiguration<T> + EF migration
Publish a RabbitMQ event                →  Write OutboxMessage in same EF transaction as business data
Consume a RabbitMQ event                →  New consumer class in Infrastructure of the relevant module
Add a background job                    →  New BackgroundService in Infrastructure
Do a Redis operation                    →  StackExchange.Redis directly in Infrastructure layer
Add an admin-only endpoint              →  [Authorize(Roles = "Admin")] + write to SharedKernel.AuditLogs
Log something                           →  ILogger<T> with named properties — never string interpolation
Search something                        →  ElasticSearch query via ISearchService abstraction
Recommend something                     →  Qdrant query via IRecommendationService abstraction
Read data for a UI screen               →  Query handler with AsNoTracking() returning a flat DTO
Mutate data                             →  Command handler with full EF tracking + SaveChangesAsync()
```

---

## 🚀 Proposed Additions (Portfolio Focus)
> **Status:** Proposals only — the phases above are unchanged. Pull items into the main roadmap when you decide to take them on.  
> **Project type:** Portfolio / learning project — priorities are the end-to-end loop (artist uploads → publishes → listener plays), discovery, and showcase features (⭐). Moderation and GDPR stay minimal.  
> **Suggested order:** P1 → P2 alongside Phase 2.3–2.6 → P3 before Phase 3 (Social) → P4 with Phase 3 → P5 with Phase 4 → P6 with Phase 5 → P7 with Phase 6.

---

### P1 — Track Audio Validation & Status Sync `[Catalog]` (do before 2.3)
**Status:** done together with 2.3 in one consumer, except the image events below.

- [x] Catalog consumer for `TrackReadyForValidationEvent` → `ffprobe` the uploaded object (real audio, codec, duration)
- [x] On success: `FileMetadata` + `TrackFile` → `Processing`, set `Track.DurationSeconds`, publish a validated event that triggers 2.3
- [x] On failure: `FileMetadata` + `TrackFile` → `Failed` with `FailureReason`
- [x] Idempotent for re-delivered events
- [ ] Stop publishing (or no-op consume) image `*ReadyForValidation` events, since images are validated in-API
- [x] xUnit tests

---

### P2 — Artist Studio `[Catalog]` `[Frontend]`
**Why:** No phase gives artists a UI to release music; `ArtistDetailPage` still uses mock data. Without it the end-to-end loop cannot be demoed.

- [ ] `UpdateArtistProfileCommand` `[Artist]` → stage name, bio, avatar/banner, genre tags (BRD FR-CAT-01)
- [ ] `IsExplicit` flag on `Track` (BRD FR-CAT-03; already used by frontend `TrackDto` and planned ES filters)
- [ ] `GetMyReleasesQuery` `[Artist]` → own albums incl. drafts with per-track processing status
- [ ] Studio pages: My Releases, Create Album/EP/Single, Edit Release, Edit Track
- [ ] Wire `BatchTrackUploadModal` to real releases with live processing status
- [ ] Publish button with checklist (cover, ≥1 track, all tracks `Available`)
- [ ] Replace mock data on artist and album pages with real API data
- [ ] Artist notified when a track finishes or fails processing (BRD FR-UPLOAD-09)

---

### P3 — Streaming Design Adjustments `[Streaming]` (apply while doing 2.4)
- [ ] Scaffold the Streaming module first (DbContext, schema, migrations, registration) — it is currently an empty project
- [ ] Private bucket: API rewrites `.m3u8` segment lines into short-lived presigned GET URLs (API stays out of segment delivery)
- [ ] Record plays from a client call after 30s of listening — the API never sees segment fetches that go straight to S3
- [ ] Guests only ever receive `preview.m3u8` and its own preview segments
- [ ] `GetRecentlyPlayedQuery` + Recently Played page (BRD Listener: "View listening history")
- [ ] ⭐ Waveform peaks extracted during 2.3 (`audio/waveforms/{trackId}.json`) → waveform scrubber in the player
- [ ] Minimal moderation: `TakeDownAlbumCommand` / `TakeDownTrackCommand` `[Admin]` + audit log; delete storage objects when a track/album is deleted

---

### P4 — Discovery Before Social `[Catalog]` `[Playlist]` `[Frontend]`
**Why:** Search is in Phase 5, so listeners can only browse for three phases. For a music product, discovery should come before social features.

- [ ] Move Phase 5.1–5.2 (ElasticSearch indexing + search) ahead of Phase 3, or add a simple interim search first
- [ ] ⭐ Real-time charts: Redis sorted sets (`ZINCRBY` per play) → Top 50, Top per genre, Trending
- [ ] Genre / mood browse pages
- [ ] Editorial playlists curated by Admin (`IsEditorial`) + configurable home page sections
- [ ] Home page: editorial picks, charts, new releases, "Jump back in"

---

### P5 — Real-time Showcase `[Social]` `[Streaming]` `[Frontend]`
- [ ] ⭐ Jam Sessions: synchronized group listening via SignalR `JamHub` (host controls, drift correction, shared queue, Redis session state)
- [ ] Live collaborative playlist updates via SignalR
- [ ] Share links for tracks/albums/playlists/artists with Open Graph preview cards; guest preview as sign-up funnel
- [ ] Public listener profile page (public playlists, followers, top artists)
- [ ] Social counts updated via events (not direct cross-module writes); feed built from a Social read model instead of cross-schema joins

---

### P6 — Wrapped & Artist Insights Upgrade `[Analytics]` `[Frontend]`
- [ ] ⭐ Animated, story-style Wrapped with a shareable summary image
- [ ] Artist dashboard: listener devices/contexts, per-track drill-down

---

### P7 — AI Discovery Upgrade `[Catalog]` `[Streaming]`
- [ ] ⭐ Stretch: audio embeddings (e.g. CLAP/OpenL3 via a small Python sidecar) for true "sounds like" instead of tag-only vectors
- [ ] Auto-generated weekly "Discover Weekly"-style playlist per user
- [ ] ⭐ Smart Radio: infinite queue drifting through nearby vectors; skips as negative signals

---

### P8 — Portfolio Readiness `[Frontend]` `[SharedKernel]`
- [ ] Seed script with royalty-free / Creative Commons music, artists, editorial playlists, and play history
- [ ] Demo accounts (Listener, Artist, Admin) documented in README
- [ ] Production Dockerfiles (API incl. FFmpeg), GitHub Actions CI, live demo deployment
- [ ] README with architecture diagram, screenshots/GIFs, and the sequence diagrams in `docs/`
- [ ] A few Playwright end-to-end flows (upload → publish → play, search → play)
- [ ] Media Session API (OS media controls) and keyboard shortcuts

---

### 🧹 Roadmap Housekeeping (suggested corrections, not applied)
- Background jobs listed as `BackgroundService` — several use Hangfire
- `IFileStorage` → actual abstraction is `IObjectStorageService`; 2.0 storage layout differs from `StorageKeyGenerator` (`audio/raw/{trackId}/{fileId}.{ext}`, `audio/hls/{trackId}/…`)
- 2.2 lists `ogg` as allowed — code allows mp3/flac/wav/aac/m4a
- 2.2.5 says "one EF transaction" — file metadata is saved first, tracks in a separate Catalog transaction
- 6.2 "MIME + magic byte validation" already done in 2.1.1; backlog "bucket lifecycle rules" already done in 2.1
- 6.5 duplicates the backlog R2/CDN item; rate limiting and CORS appear in both 6.2 and the backlog

### 🚫 Out of Scope (portfolio project)
- Subscriptions, payments, ads, artist payouts
- Full moderation queue, user reports, audio fingerprinting / copyright detection
- GDPR data export & account deletion workflows
- Native mobile apps, podcasts, OAuth social login, 2FA

---

## Archived Phases

### 1.2 — Identity Module: Registration & Login `[Identity]`
**Features:** Register, Email verification, Login, Logout  
**Tables:** `Identity.Users`, `Identity.RefreshTokens`  
**Redis:** `email_verify:{userId}`, `login_fails:{email}`, `blacklist:{jti}`

- [x] `RegisterCommand` → BCrypt hash → insert `Identity.Users` → write `OutboxMessage` (UserRegistered)
- [x] `LoginCommand` → BCrypt verify → issue JWT (15 min) + refresh token (7 days, hashed in `RefreshTokens`)
- [x] `RefreshTokenCommand` → validate hash → rotate token → issue new JWT
- [x] `LogoutCommand` → revoke refresh token in DB → add jti to Redis blacklist
- [x] `VerifyEmailCommand` → validate Redis key → set `IsEmailVerified = 1`
- [x] Account lockout: Redis `login_fails:{email}` INCR, lock after 5
- [x] `[Authorize]` middleware wired up with role claims
- [x] FluentValidation on all commands
- [x] xUnit tests for all handlers

### 1.2.5 — Refactoring: Cache Keys `[SharedKernel]`
**Features:** Refactor caching key constants to be inline functions to handle building the key safely.

- [x] Convert `Constants.Caching` and `SharedConstants.Caching` constants into helper methods/functions that accept parameters (e.g. `UserId`, `Jti`) to prevent manual string concatenation when building cache keys.
- [x] Update all calling locations in Identity handlers and TokenService.

### 1.2.6 — Roadmap Feature: Account Lockout Refinement `[Identity]`
**Features:** Advanced lockouts (planned for later).

- [x] Implement temporary lockout on failed logins to prevent additional attempts.
- [x] If failed attempts exceed a certain threshold, apply a soft lock (user cannot login for X amount of time).
- [x] If attempts hit a higher threshold, apply a hard lock (requires admin unlock).

### 1.3 — Identity Module: Password Reset `[Identity]`
**Features:** Forgot password, Reset password  
**Redis:** `pwd_reset:{userId}` TTL 1h

- [x] `ForgotPasswordCommand` → generate token → store in Redis → log email for now
- [x] `ResetPasswordCommand` → validate Redis token → BCrypt new hash → delete Redis key
- [x] xUnit tests

---

### 1.4 — Catalog Module: Genres & Artists `[Catalog]`
**Features:** Admin creates genres/moods, Artist profile browsing  
**Tables:** `Catalog.Genres`, `Catalog.Artists`

- [x] **Infrastructure: Read Context & Repository**
  - [x] `CatalogReadDbContext` — inherits same entity configs as `CatalogDbContext`, sets `QueryTrackingBehavior = NoTracking` globally, throws on `SaveChanges()` to prevent accidental writes
  - [x] `ICatalogReadRepository<T>` — read-only interface: `GetAll()`, `GetByID()`, `GetByCondition()`, `CheckExistsByID()`, `CheckExistsByCondition()` — no write methods
  - [x] `CatalogReadRepository<T>` — backed by `CatalogReadDbContext`
  - [x] DI registration: `ICatalogRepository<T>` → `CatalogDbContext`, `ICatalogReadRepository<T>` → `CatalogReadDbContext`
- [x] `CreateGenreCommand` `[Admin]` → insert `Catalog.Genres`
- [x] `UpdateGenreCommand` `[Admin]` → update `Catalog.Genres`
- [x] `ListGenresQuery` → list all genres/moods (Redis cached), uses `ICatalogReadRepository`
- [x] `ApplyForArtistAccountCommand` `[Listener]` → insert `Catalog.ArtistAccountApprovals` (Status=Pending), one-per-user unique constraint enforced
- [x] `ApproveArtistAccountCommand` `[Admin]` → create `Catalog.Artists` row + set approval Status=Approved + write `OutboxMessage` (ArtistApproved) + write `SharedKernel.AuditLogs` — uses `ICatalogRepository` (read-then-mutate stays on write side)
- [x] `RejectArtistAccountCommand` `[Admin]` → set approval Status=Rejected + store `RejectionReason` + write `SharedKernel.AuditLogs`
- [x] `ListArtistAccountApprovalsQuery` `[Admin]` → paginated list of approvals filtered by Status (default: Pending), uses `ICatalogReadRepository`, no cache
- [x] `GetMyArtistApplicationStatusQuery` `[Listener]` → returns the caller's own `ArtistAccountApproval` status and rejection reason if any
- [x] `GetArtistProfileQuery` → returns artist + top tracks + albums, uses `ICatalogReadRepository`
- [x] xUnit tests

---

### 1.5 — Catalog Module: Albums & Tracks `[Catalog]`
**Features:** Full release lifecycle for artists (Singles, EPs, Albums), metadata management, and catalog discovery.  
**Tables:** `Catalog.Albums`, `Catalog.Tracks`, `Catalog.TrackGenres`, `Catalog.AlbumGenres`, `Catalog.AlbumArtists`, `Catalog.TrackArtists`

#### 🎵 Release Creation Flows (Artist Studio)
- [x] `CreateSingleCommand` `[Artist]` → **1-step Single Release:** Atomically creates Single Album + Track in 1 request.
- [x] `CreateAlbumCommand` `[Artist]` → **Multi-track Release Builder:** Creates empty Album container (Album/EP) for adding tracks.
- [x] `CreateTrackCommand` `[Artist]` → **Track Builder:** Atomically creates track within an album (auto-increments track number, links genres & artists) and returns a presigned S3 PUT URL for immediate raw audio upload.
- [x] `PublishAlbumCommand` `[Artist]` → **Publish Release:** Validates tracklist and sets `IsPublished = true` (makes release live to listeners).

#### 🛠️ Release Management Flows (Artist Studio)
- [x] `EditAlbumCommand` `[Artist]` → **Edit Album Form:** Bulk updates title, cover art, release date, genres, and collaborating artists.
- [x] `UpdateTrackCommand` `[Artist]` → **Edit Track Modal:** Bulk updates track title, genres, and replaces featured artists list.
- [x] `DeleteTrackCommand` `[Artist]` → **Remove Track:** Soft deletes track from album, decrements `TrackCount`, and re-gaps track numbers.
- [x] `MoveTrackToAlbumCommand` `[Artist]` → **Move Track:** Reassigns track to another album (preserves audio/stats, updates counts & re-gaps both albums).

#### 🎧 Discovery & Playback Flows (Public / Listener)
- [x] `GetAlbumQuery` → **Album View:** Full album details with ordered tracklist, artist credits, and genres.
- [x] `GetNewReleasesQuery` → **Home Screen Carousel:** Top recently released published albums (Redis cached).
- [x] `ListAlbumsQuery` → **Search & Browse Screen:** Paginated list with search, genre, artist, and publication filters (Redis cached).
- [x] xUnit tests

---

### 1.5.1 — Catalog Module: Repository Architecture Refactoring `[Catalog]`
> **Goal:** Standardize all Catalog command and query handlers to use `ICatalogRepository<TEntity>` (write) and `ICatalogReadRepository<TEntity>` (read/no-tracking) instead of injecting raw `CatalogDbContext` / `CatalogReadDbContext`, and utilize `SaveInclude` for zero-read partial updates.

#### 🏛️ Phase 1.4 Handlers Refactoring (Genres & Artists)
- [x] `CreateGenreCommandHandler` → inject `ICatalogRepository<Genre>`
- [x] `UpdateGenreCommandHandler` → inject `ICatalogRepository<Genre>` + use `SaveInclude` for Name/Type updates
- [x] `ListGenresQueryHandler` → inject `ICatalogReadRepository<Genre>`
- [x] `ApplyForArtistAccountCommandHandler` → inject `ICatalogRepository<ArtistAccountApproval>`
- [x] `ApproveArtistAccountCommandHandler` → inject `ICatalogRepository<ArtistAccountApproval>`, `ICatalogRepository<Artist>` + use `SaveInclude` for Status
- [x] `RejectArtistAccountCommandHandler` → inject `ICatalogRepository<ArtistAccountApproval>` + use `SaveInclude` for Status/RejectionReason
- [x] `ListArtistAccountApprovalsQueryHandler` → inject `ICatalogReadRepository<ArtistAccountApproval>`
- [x] `GetMyArtistApplicationStatusQueryHandler` → inject `ICatalogReadRepository<ArtistAccountApproval>`
- [x] `GetArtistProfileQueryHandler` → inject `ICatalogReadRepository<Artist>`, `ICatalogReadRepository<Album>`, `ICatalogReadRepository<Track>`

---

### 1.6 — Playlist Module: Core Playlists & Library `[Playlist]`
**Features:** Full playlist lifecycle (Create/Edit/Delete), track curation (Add/Remove/Reorder), Liked Content (Tracks/Albums/Playlists), and comprehensive Library/Browse queries.  
**Tables:** `Playlist.Playlists`, `Playlist.PlaylistTracks`, `Playlist.LikedTracks`, `Playlist.LikedAlbums`, `Playlist.LikedPlaylists`

#### 📋 Playlist Management Flows (Commands)
- [x] `CreatePlaylistCommand` `[Listener]` → Creates custom playlist (Title, Description, Visibility: Private/Public/Collaborative).
- [x] `EditPlaylistCommand` `[Listener]` → Updates playlist metadata (Title, Description, Visibility).
- [x] `DeletePlaylistCommand` `[Listener]` → Soft deletes playlist (checks ownership, 403 Forbidden if `IsSystem = true`).

#### 🎵 Playlist Track Operations (Commands)
- [x] `AddTrackToPlaylistCommand` `[Listener]` → Adds track to playlist at `Position = (MaxPosition + 1)`, updates denormalized `TrackCount` and `TotalDurationSeconds`.
- [x] `RemoveTrackFromPlaylistCommand` `[Listener]` → Removes track from playlist, re-gaps remaining track positions, updates counts.
- [x] `ReorderPlaylistTracksCommand` `[Listener]` → Updates track positions (drag-and-drop support: moves track from source position to destination position and shifts intermediate tracks).

#### ❤️ Likes & Saved Content (Commands)
- [x] `LikeTrackCommand` `[Listener]` → Inserts `Playlist.LikedTracks` + automatically appends track to user's system "Liked Songs" playlist (`PlaylistTracks`) + increments `Catalog.Tracks.LikeCount`.
- [x] `UnlikeTrackCommand` `[Listener]` → Deletes from `Playlist.LikedTracks` and removes from system "Liked Songs" playlist + decrements `Catalog.Tracks.LikeCount`.
- [x] `LikeAlbumCommand` / `UnlikeAlbumCommand` `[Listener]` → Saves/unsaves album to user's library (`Playlist.LikedAlbums`).
- [x] `LikePlaylistCommand` / `UnlikePlaylistCommand` `[Listener]` → Saves/follows another user's public playlist (`Playlist.LikedPlaylists`).

#### 🎧 Playlist & Library Queries (Read Side)
- [x] `GetPlaylistQuery` → **Full Playlist View (`/playlist/:id`):** Full details (Title, Description, CoverImageUrl, Owner, TrackCount, TotalDurationSeconds, FollowerCount, IsLikedByCurrentUser) + ordered track list with artist credits and like status.
- [x] `GetLikedSongsPlaylistQuery` → **Liked Songs View (`/collection/tracks`):** Returns user's system "Liked Songs" playlist with all liked tracks ordered by `AddedAt DESC`.
- [x] `GetMyPlaylistsSimpleQuery` → **"Add to Playlist" Modal & Quick Menu:** Lightweight list of user's editable playlists (`Id`, `Title`, `CoverImageUrl`, `TrackCount`, `ContainsTrack` boolean for given `TrackId`).
- [x] `GetLibraryQuery` → **Sidebar & `/library` Page:** Aggregated view of user's library items (Owned Playlists, Liked Playlists, Liked Albums, Followed Artists) with type filtering (`all` | `playlists` | `albums` | `artists`) and sorting (`recently_added`, `alphabetical`, `creator`).
- [x] `ListPublicPlaylistsQuery` → **Search & Explore:** Paginated public playlists with search term, mood/genre, and popularity filters (Redis cached).
- [x] `GetUserPublicPlaylistsQuery` → **Profile View:** List of public playlists created by a specific user/artist profile (`/user/:id` or `/artist/:id`).

#### 📨 Messaging & Event Consumers (Cross-Module)
- [x] `UserRegisteredConsumer` `[Playlist]` → Consumes `UserRegisteredEvent` from Identity module to automatically provision the system "Liked Songs" playlist (`IsSystem = true`, `Visibility = Private`) for every new user.
- [x] xUnit tests

---

### ~~1.7 — SharedKernel Module: Outbox Processor `[SharedKernel]`~~ (CANCELED — Replaced by MassTransit Transactional Outbox)
> **Status:** *Canceled & Superseded.* Replaced by MassTransit's native EF Core Transactional Outbox and built-in background delivery service (`BusOutboxNotificationService` & `OutboxDeliveryService`). Custom polling worker is no longer needed.

---

### 1.8 — Frontend Shell `[Frontend]`
**Technologies:** React + Vite, React Router v6, TanStack Query, Axios, Tailwind CSS, React Context + useReducer

- [x] Project scaffold with Vite
- [x] Routing: `/`, `/login`, `/register`, `/artist/:id`, `/album/:id`, `/playlist/:id`, `/library`
- [x] Axios instance with JWT interceptor (attach token, refresh on 401)
- [x] Auth context (login state, user role)
- [x] Player context shell (useReducer / state structure + playback engine)
- [x] Spotify UI Layout & Pages — authentic dark theme, 3-panel shell, topbar blur, bottom player bar, responsive grids

---

### 1.9 — User Profile & Cover Images `[Identity]`
**Features:** Support profile cover/banner images and clean up profile images at the User level.
- [x] Add `CoverImageUrl` to `Identity.UserProfiles` (EF migration `AddCoverImageUrlToUserProfile`)
- [x] Update `UserProfile` entity class and configuration
- [x] Create `UpdateProfileImagesCommand` & endpoint `PUT v1/auth/profile/images` (allows updating `ProfilePicUrl` and `CoverImageUrl`)
- [x] Create `GetMyProfileQuery` & endpoint `GET v1/auth/profile/me` and DTOs including `CoverImageUrl`
- [x] xUnit tests (all 51 Identity tests passing)

---

### 1.9.5 — Brainstorm: Notification Module `[SharedKernel]` `[Identity]` `[Social]`
> **Status:** *Deferred to Phase 3.* Initial brainstorm concluded that in-app notifications (bell, SignalR push, read/unread tracking, preferences) belong inside the `Social` module, since ~90% of notification triggers are social events (follows, posts, new releases from followed artists). Transactional emails (OTP, password reset, welcome) stay in each module using SharedKernel's `IEmailService`. If Social's notification scope outgrows the module, extract to a dedicated `SoundWave.Notification` module at that point.  
> **Reference:** [`agent/plans/notification_vision.md`](file:///c:/Users/Ahmad/Projects/SoundWave/agent/plans/notification_vision.md) (architectural vision doc, kept for Phase 3 reference).
- [x] Evaluate domain boundaries: cross-module events (`TrackReady`, `ArtistApproved`, `UserFollowedArtist`, `CollabInvite`)
- [x] Analyze table ownership → decided: `Social.Notifications` (Social module owns notifications until extraction is warranted)
- [x] Assess future real-time requirements (SignalR push notification hub & MassTransit consumers)
- [x] Decision: defer implementation to Phase 3 — Social module will own in-app notifications

---

### 1.9.6 — API Standardization `[SharedKernel]`
**Goal:** Standardize API tags, URL conventions, endpoint routes, response envelopes, and shared DbContext infrastructure across all modules.
- [x] Review and standardize OpenAPI / Swagger tags across all 46 endpoints (granular sub-tags: `"Auth"`, `"Genres"`, `"Albums"`, `"Tracks"`, `"Artists"`, `"Playlists"`, `"Playlist Tracks"`, `"Likes"`, `"Library"`)
- [x] Audit and align route URL naming conventions:
  - Prefixed Identity routes with `api/v1/auth/`
  - Moved Playlist like/unlike endpoints under `api/v1/playlists/likes/`
  - Renamed Identity `SCHEMA_NAME` to `"Auth"` and added EF migration `RenameIdentitySchemaToAuth`
  - Configured global `api/v1` route group in `Program.cs` and stripped redundant prefixes from all 46 endpoints
  - Aligned frontend client service routes (`authService.ts`, `api.ts`, `catalogService.ts`)
- [x] Standardize response envelopes: verified `SuccessResponse<PaginatedResponse<T>>` is uniformly returned across all paginated endpoints
- [x] Shared Base DbContext: extracted `BaseModuleDbContext` and `BaseModuleReadDbContext` in `SharedKernel/Data` to centralize audit stamping, schema scoping, and outbox setup across all 5 module contexts
- [x] Entity self-manipulation — evaluated; pragmatic handler validation retained, adopt entity domain methods incrementally where complex invariants emerge

---

### 1.9.7 — Catalog Module: Email Ownership & Cross-Module UserLookup `[Catalog]` `[Identity]`
**Goal:** Make Catalog own its own artist-related emails instead of routing through Identity as a middleman. Add a read-only `UserLookup` entity in `CatalogReadDbContext` mapped to `Identity.Users` for resolving user name/email directly.

- [x] Add read-only `UserLookup` entity (Id, Email, FirstName, LastName) in `CatalogReadDbContext` mapped to `Auth.Users` & `Auth.UserProfiles` tables — no FK, no write operations, `AsNoTracking` only
- [x] Create `ArtistApplicationApprovedEmailConsumer` in Catalog to resolve user data via `UserLookup` and enqueue email via `ISendEmailJob`/`IEmailService`
- [x] Create `ArtistApplicationRejectedEmailConsumer` in Catalog — same pattern
- [x] Create `ArtistApplicationSubmittedEmailConsumer` in Catalog — same pattern
- [x] Move artist-related email templates into `Catalog/Templates/EmailTemplates/`
- [x] Simplify Identity's `ArtistApplicationApprovedConsumer` to only upgrade user role to `Artist` (delete obsolete middleman consumers `ArtistApplicationSubmittedConsumer` & `ArtistApplicationRejectedConsumer`)
- [x] xUnit tests (all 244 tests passing)




