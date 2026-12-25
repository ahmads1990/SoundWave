# 🎵 SoundWave

![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![SQL Server](https://img.shields.io/badge/SQL%20Server-CC2927?style=for-the-badge&logo=microsoft-sql-server&logoColor=white)
![Redis](https://img.shields.io/badge/Redis-DC382D?style=for-the-badge&logo=redis&logoColor=white)
![RabbitMQ](https://img.shields.io/badge/RabbitMQ-FF6600?style=for-the-badge&logo=rabbitmq&logoColor=white)
![React](https://img.shields.io/badge/React-18-61DAFB?style=for-the-badge&logo=react&logoColor=black)

**A Spotify-style music platform: a .NET modular monolith with an event-driven audio pipeline and a React client.**

Artists upload music, FFmpeg turns it into HLS streams in the background, and listeners browse releases and build playlists.

> **Status:** in active development. Accounts, the catalog, the artist studio, uploads and playlists work today. **Audio processing is being redesigned and playback comes next**, so you can't publish new tracks or listen yet. See [what's built](docs/features.md).

## ✨ Highlights

- **Modular monolith:** Identity, Catalog and Playlist each own their code and SQL schema, and communicate through events.
- **Vertical slices and CQRS:** each use case has its own folder, with separate read and write paths.
- **Reliable events:** a transactional outbox saves each event in the same transaction as the data it describes.
- **Direct-to-storage uploads:** audio goes straight from the browser to S3-compatible storage through presigned URLs.
- **Background audio processing:** uploads are checked by content, then converted to HLS with a 30-second preview. Scheduled jobs recover stuck uploads.
- **Account security:** rotating refresh tokens, token revocation on sign-out and two levels of account lockout.

## 📚 Documentation

| Document | What's in it |
|---|---|
| [Features](docs/features.md) | What's built, partly built and planned |
| [Architecture](docs/architecture.md) | Modules, boundaries, events, main flows and security |
| [Diagrams](docs/diagrams/README.md) | Interactive system, data and sequence diagrams |
| [Roadmap](agent/ROADMAP.md) | Detailed plan by phase |

## 🛠️ Tech stack

| Area | Technology |
|---|---|
| API | .NET 10, ASP.NET Core Minimal APIs, MediatR, FluentValidation, Mapster |
| Data | SQL Server, EF Core 10, Redis |
| Messaging and jobs | RabbitMQ, MassTransit, Hangfire |
| Media | FFmpeg, HLS, RustFS through the AWS S3 SDK |
| Email and logs | MailKit, Serilog, Seq |
| Web client | React 18, TypeScript, Vite, Tailwind CSS |
| Tests | xUnit, FluentAssertions, Moq, Vitest |

## 📁 Project structure

```
SoundWave/
├── src/
│   ├── SoundWave.API/              # Startup, middleware, EF migrations
│   ├── SoundWave.SharedKernel/     # Storage, caching, email, messaging, base types
│   └── Modules/
│       ├── SoundWave.Identity/     # Accounts and sign-in
│       ├── SoundWave.Catalog/      # Artists, albums, tracks, audio processing
│       ├── SoundWave.Playlist/     # Playlists, likes, library
│       ├── SoundWave.*.Contracts/  # Events shared between modules
│       └── SoundWave.Streaming/, Social/, Analytics/   # Planned, empty for now
├── tests/                          # One test project per module
├── client/                         # React web client
├── docs/                           # Architecture, features, diagrams
└── docker-compose.yml              # Redis, RabbitMQ, RustFS, Seq
```

## 🚀 Getting started

### You need

- [.NET 10 SDK](https://dotnet.microsoft.com/download) and the EF tool: `dotnet tool install --global dotnet-ef`
- **SQL Server**, installed separately because Docker Compose doesn't include it
- [Docker Desktop](https://www.docker.com/products/docker-desktop/)
- [FFmpeg](https://ffmpeg.org/download.html), with `ffmpeg` and `ffprobe` on your `PATH`
- Node.js 20+
- An SMTP server for emails, such as a local mail catcher on port 1025

### 1. Clone and start the services

```bash
git clone https://github.com/ahmads1990/SoundWave.git
cd SoundWave
docker compose up -d
```

### 2. Configure the API

Copy `src/SoundWave.API/appsettings.example.json` to `appsettings.json` in the same folder, then set:

| Setting | Value |
|---|---|
| `ConnectionStrings:DefaultConnection` | Your SQL Server |
| `Jwt:Key` | A random secret of at least 32 characters |
| `RedisConfig:Password` | Empty, because the Compose Redis has no password |
| `SMTPConfig` | Your mail server |

`appsettings.json` is ignored by git. Keep your secrets there.

### 3. Create the database and run the API

```bash
dotnet ef database update --project src/SoundWave.API --context AppDbContext
dotnet run --project src/SoundWave.API
```

### 4. Run the web client

Copy `client/.env.example` to `client/.env`, then:

```bash
cd client
npm install
npm run dev
```

### Where to find things

| Service | Address |
|---|---|
| Web client | http://localhost:3000 |
| API reference (Scalar) | http://localhost:5278/scalar/v1 |
| Hangfire dashboard | http://localhost:5278/hangfire |
| Seq logs | http://localhost:5341 |
| RabbitMQ console | http://localhost:15672 |
| RustFS console | http://localhost:9001 |

The API reference is generated from the code and lists every endpoint. It's available in Development only.

## 🧪 Testing

```bash
dotnet test
```

The database tests need **SQL Server LocalDB**, so they run on Windows. They delete and recreate their own `SoundWave*_Test` databases.

For the web client, run `npm test` in `client/`.

## 🗺️ Roadmap

| Phase | Focus | Status |
|:---:|---|:---:|
| 1 | Accounts, catalog, playlists, web client shell | ✅ Done |
| 2.1–2.2 | Storage, uploads | ✅ Done |
| 2.3–2.6 | Audio processing, streaming, queue, working player | 🔜 Next |
| 3 | Following, posts, notifications | 📅 Planned |
| 4 | Analytics | 📅 Planned |
| 5 | Search and recommendations | 📅 Planned |
| 6 | Hardening, monitoring, deployment | 📅 Planned |

## 👤 Author

**Ahmad** · [GitHub](https://github.com/ahmads1990)
