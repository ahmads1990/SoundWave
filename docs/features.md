# Features

What SoundWave can do today, by module. How it works is in [architecture.md](architecture.md); detailed plans are in the [roadmap](../agent/ROADMAP.md).

✅ Built · 🟡 Partly built · 📅 Planned

**The main gap:** artists can upload, process and publish music, but **listeners can't play it yet**. Playback is Phase 2.4–2.6.

## Accounts (Identity)

| Feature | Status | Notes |
|---|:---:|---|
| Register and verify email | ✅ | One-time code by email |
| Sign in, refresh, sign out | ✅ | Refresh tokens rotate, sign-out revokes the access token |
| Reset password | ✅ | One-time code by email |
| Account lockout | ✅ | Temporary, then until unlocked. There is no unlock screen |
| Profile with avatar and banner | ✅ | |
| Country list | 🟡 | Hardcoded in the web client |

## Music catalog (Catalog)

| Feature | Status | Notes |
|---|:---:|---|
| Genres and moods | ✅ | Managed by admins |
| Artist applications | ✅ | Listeners apply, admins approve or reject, results are emailed |
| Artist profiles | ✅ | Artists can edit their own |
| Browse albums and new releases | ✅ | Public, published albums only |
| Search | 📅 | Phase 5. The web search page shows demo content |

## Artist studio (Catalog)

| Feature | Status | Notes |
|---|:---:|---|
| Create singles, EPs and albums | ✅ | |
| Add, edit, move and delete tracks | ✅ | Featured artists and genres supported |
| Upload audio, one track or many | ✅ | Straight to storage: MP3, FLAC, WAV, AAC or M4A, up to 50 MB |
| Audio processing | ✅ | Full HLS stream and a 30-second preview |
| Track processing status | 🟡 | Works, but shows `PendingUpload` until processing starts, even after the file has arrived |
| Publish an album | ✅ | Primary artist only, once every track is ready |

## Playlists and library (Playlist)

| Feature | Status | Notes |
|---|:---:|---|
| Create, edit and delete playlists | ✅ | |
| Add, remove and reorder tracks | ✅ | Owner only |
| Liked Songs | ✅ | Created automatically for each user, can't be deleted |
| Like tracks, save albums, follow playlists | ✅ | |
| Library | ✅ | Playlists and albums, filtered and sorted |
| Collaborative playlists | 🟡 | The setting exists, but collaborators can't be added and can't edit. Phase 3.4 |
| Track details in playlists | 🟡 | The web client shows track IDs instead of titles |

## Playback (Streaming)

| Feature | Status | Notes |
|---|:---:|---|
| Stream full tracks and guest previews | 📅 | Phase 2.4. The audio files are already produced |
| Play counts and resume position | 📅 | Phase 2.4 |
| Saved queue, shuffle and repeat | 📅 | Phase 2.5 |
| Web player | 🟡 | The interface exists with demo tracks and plays no sound. Phase 2.6 |

## In the API but not in the web client

"Built" above means the API supports it. These still have no screen or button:

- **Verifying an email address.** Unverified accounts can't sign in, so someone who registers in the web client can't finish there.
- Applying to become an artist, and approving or rejecting applications.
- Liking or unliking a track. The player's like button changes only the page.
- Adding a track to a playlist, and reordering playlist tracks.
- Moving a track to another album, and managing genres.

## Later phases

| Area | Status | Phase |
|---|:---:|---|
| Following, artist posts, notifications, home feed | 📅 | 3 |
| Artist, listener and admin statistics | 📅 | 4 |
| Search and recommendations | 📅 | 5 |
| Monitoring, hardening, deployment | 📅 | 6 |

## Out of scope

SoundWave is a portfolio project, so it won't include payments, ads, artist payouts, a full moderation system, GDPR workflows, native mobile apps or podcasts.

## Keeping this file current

Update the status in the same change that adds or finishes a feature. Keep task lists in the roadmap, not here.
