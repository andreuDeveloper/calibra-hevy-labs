# Calibra

> **Same lift, different machine.** Brand and model profiles for your Hevy exercises, so switching machines or gyms never corrupts your training history.

Built for **Hevy Labs** (First Edition, 2026). Submissions close **16 January 2027, 23:59 PST**.

## Quick start

**Requirements:** .NET SDK 10, Node.js 22+.

```powershell
# 1. Build the Angular client into src/Calibra.Web/wwwroot
cd client; npm install; npx ng build; cd ..

# 2. Run the API (serves the client too) on http://localhost:5000
dotnet run --project src/Calibra.Web --launch-profile http
```

Open http://localhost:5000 and choose **Try it with sample data**. The demo needs no Hevy account: it creates ten months of sample workouts with a gym change, two rowing stations used alternately and a few `#brand:matrix` tags, and its "Hevy" is a local copy, so tag writing can be tried safely.

For front-end work with live reload, run the API as above and `npx ng serve` in `client/` (http://localhost:4200, proxied to the API).

Tests: `dotnet test` (domain logic, tag editing and the Hevy PUT body round trip).

### Connecting real Hevy accounts

1. Create an OAuth app at [developers.hevy.com/apps](https://developers.hevy.com/apps):
   - **Name:** e.g. *Calibra for Hevy* (present it as a companion, never as endorsed by Hevy).
   - **Redirect URIs:** `{your origin}/auth/callback`, e.g. `https://localhost:5001/auth/callback` (API on https), `http://localhost:4200/auth/callback` (ng serve) and the production URL.
   - **Scopes:** `modify-workout` (includes `read-workout`) and `read-exercise`.
   - **Webhook URL** (optional, public URL only): `{your origin}/webhooks/hevy`.
2. Store the credentials outside the repository:
   ```powershell
   dotnet user-secrets --project src/Calibra.Web set "Hevy:ClientId" "<client id>"
   ```
   ```powershell
   dotnet user-secrets --project src/Calibra.Web set "Hevy:ClientSecret" "<client secret>"
   ```
   In production use environment variables `Hevy__ClientId` and `Hevy__ClientSecret`.
3. The app works for up to 10 Hevy accounts straight away. **Apply for review** in the portal before the judges test it.

### Deploying

`docker build -t calibra .` builds the client, runs the tests and publishes the API. The container listens on port 8080 and keeps the SQLite database and data-protection keys in `/data` (mount a volume there). For PostgreSQL set `Database__Provider=postgres` and `ConnectionStrings__Default`. Any HTTPS host works (Railway, Fly.io, Azure App Service, a VPS).

---

## 1. The problem

In Hevy, an exercise such as *Triceps Pushdown (Cable)* is a single exercise, no matter which machine you use. But every machine loads differently:

- You change gyms and 40 kg on the old cable becomes 25 kg on the new one.
- Your gym has two cable stations from different brands and you alternate between them.
- The gym replaces your usual machine with another brand.

As a result:

- **Mixed history:** the chart goes up and down without any real progress or regression.
- **Fake PRs:** a record set on a "lighter" machine is not a real record.
- **No reference point:** on a new machine you have no idea what weight to start with.

The usual workaround is to duplicate the exercise as a custom one with the brand in brackets. That clutters the app with duplicates, breaks the continuity of your history and, on the free plan, runs into the custom exercise limit.

## 2. The solution

A web app connected to Hevy that adds **machine profiles** to each exercise:

- **Base profile:** the exercise as it is in Hevy. If you do nothing, everything stays here.
- **Specific profiles:** `Matrix › Versa`, `Hammer Strength › Select`, `My hometown cable`... Each one with its own history, records and conversion factor relative to the base.
- **No duplicates in Hevy:** the exercise stays a single exercise in Hevy. Calibra only adds a machine tag to the exercise note, so your Hevy history documents itself and keeps that information even without Calibra.

## 3. How it works

### 3.1 At the gym: tags in the exercise note

You train in Hevy as usual. When you use a machine other than your usual one, add a tag to the **exercise note** of that workout:

```
#brand:matrix
#brand:matrix-versa
#brand:vivagym
```

The `brand:` prefix keeps Calibra tags apart from any hashtag you already use (`#pr`, `#dropset`…), so existing notes are never misread.

On sync, Calibra reads the notes through the API and assigns each exercise to the right profile.

### 3.2 How the profile is chosen (in order of priority)

1. **Tag in the note** (`#brand:matrix`): always wins.
2. **Manual assignment** made in Calibra.
3. **Default profile of the active gym** on that date (e.g. "since 3 March, gym B → triceps pushdown = Matrix").
4. **Base profile**, if none of the above applies.

If the weight is far off what is normal for that profile, Calibra flags the session as **uncertain** and shows it on the Review screen.

### 3.3 Past history

On first connection, Calibra analyses your history and suggests splits:

> "Your triceps pushdown dropped from ~40 kg to ~25 kg on 3 March, and 5 other machine exercises dropped on the same day. Did you change gyms?"

You confirm, name the profiles, and your past history is split retroactively.

### 3.4 Writing tags back to Hevy

When you confirm a profile in Calibra (on the Review screen, the first review or the exercise page), Calibra writes the matching tag into that exercise's note in Hevy:

- **Only after confirmation.** Nothing is written to Hevy without your explicit approval.
- **Bulk apply with preview.** "Apply `#brand:matrix` to the 23 detected sessions" shows the list of changes before writing.
- **Only the note changes.** The tag is appended to the existing note text; sets, weights, reps and everything else stay exactly as they were.
- **Undo.** Calibra keeps the original note and can restore it.

Because the tag ends up in Hevy, the next sync reads it like any other tag: Hevy stays the source of truth.

## 4. Features

### MVP (competition)

- [x] Sign in with Hevy (OAuth) and sync workout history (full import, then `/workouts/events`, webhooks and a periodic sync).
- [x] Read `#brand:{name}` tags from exercise notes, with aliases and typo suggestions.
- [x] **Machines section:** profiles grouped by brand, with a preloaded list of common brands suggested when creating a profile.
- [x] Per-exercise profiles: base + specific, with brand, model, name and tag.
- [x] Exercise page: tabs per profile, chart, history and real PRs.
- [x] Unified view: one continuous progress line, converted with the factors.
- [x] Conversion factor between profiles, with a confidence level.
- [x] Converter: "40 kg on X → start with ~25 kg on Y".
- [x] Detection of machine or gym changes in past history.
- [x] Review screen for gym changes, two-machine alternation, unknown tags and unusual weights.
- [x] Write confirmed tags into Hevy exercise notes (single or bulk with preview, with undo).
- [x] Demo mode with sample data for users without history.
- [x] English and Spanish. The language follows the browser, and a selector in the top bar changes and remembers it.
- [ ] Test with real Hevy accounts (needs the OAuth app).

### After the competition

- [ ] Write the suggested weight for the current machine into Hevy routine notes.
- [ ] Gyms with default profiles and one-click gym switching.
- [ ] Post-workout prompt to assign the machine (installable web app with notifications).
- [ ] Community table of equivalences between brands and models (anonymised, opt-in).
- [ ] Chrome extension that shows profiles inside hevy.com.
- [ ] Theoretical cable factor (1:1, 2:1, 4:1 ratios) and calibration with a luggage scale.

## 5. Screens

| Screen | What it shows |
|---|---|
| **Welcome** | "Sign in with Hevy" button and "Try with sample data" button. |
| **First review** | Tags found and changes detected in history, for confirmation. |
| **Home** | Machine exercises with their profiles, and pending alerts. |
| **Exercise** | Tabs per profile, chart, PRs, factors and an editable list of sessions. |
| **Brands** | Brands, models and machines; create, edit and merge duplicates. |
| **Converter** | Exercise + source machine + weight → estimated weight on the target machine. |
| **Review** | Uncertain or untagged sessions, with a suggested profile. |
| **Settings** | Custom tags, units, language and disconnect Hevy. |

## 6. Architecture

```
┌────────────┐   OAuth + API    ┌──────────────────────┐
│    Hevy    │ ◄──────────────► │   Calibra (server)   │
│ (app/web)  │   workouts,      │   ASP.NET Core       │
└────────────┘   notes, routines│   · Sync             │
      ▲                         │   · Tag parser       │
      │ trains and tags         │   · Factors          │
      │                         │   · Change detection │
      │                         │   · Tag writer       │
   [user] ───── Angular SPA ──► │   JSON API + cookie  │
                                └─────────┬────────────┘
                                          │ EF Core
                                    ┌─────▼─────┐
                                    │ Database  │
                                    └───────────┘
```

**Stack**

- **Backend:** ASP.NET Core on .NET 10 (LTS), minimal APIs. It is required: Hevy's token exchange needs the client secret, refresh tokens are single use, and webhooks are signed with the secret.
- **Auth:** the server does the OAuth flow, keeps Hevy tokens encrypted (Data Protection) and gives the browser only an HttpOnly session cookie. State-changing API calls need an `X-Calibra` header (CSRF defence).
- **Frontend:** Angular 22 (standalone components, signals), served by the API from `wwwroot` on the same origin.
- **Data:** EF Core with SQLite by default, PostgreSQL by configuration. Workouts are cached as Hevy's raw JSON and can always be rebuilt from Hevy.
- **Sync:** a `BackgroundService` with a queue (one sync at a time, ~3 requests/second to stay under Hevy's shared 1,000 requests / 5 min per IP), plus webhooks and a periodic sync at a random minute.
- **Charts:** a small dependency-free SVG component.
- **Hosting:** Docker image, any HTTPS host.

## 7. Data model

Hevy is the source of truth for workouts. Calibra only stores what Hevy doesn't have.

```csharp
public class AppUser
{
    public Guid Id { get; set; }
    public string HevyUserId { get; set; } = "";
    public string AccessToken { get; set; } = "";   // encrypted
    public string RefreshToken { get; set; } = "";  // encrypted
    public DateTimeOffset? LastSyncAt { get; set; }
}

public class Brand            // Matrix, Hammer Strength, Technogym...
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public bool IsGlobal { get; set; }            // preloaded or user-created
    public Guid? OwnerUserId { get; set; }
}

public class MachineModel     // Matrix › Versa
{
    public Guid Id { get; set; }
    public Guid BrandId { get; set; }
    public string Name { get; set; } = "";        // "Generic" if unknown
}

public class Machine          // Optional: a specific unit ("Cable by the window")
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid ModelId { get; set; }
    public string Nickname { get; set; } = "";
}

public class ExerciseProfile  // Triceps Pushdown + Matrix Versa
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string HevyExerciseTemplateId { get; set; } = "";
    public Guid? BrandId { get; set; }
    public Guid? ModelId { get; set; }
    public Guid? MachineId { get; set; }
    public string Tag { get; set; } = "";         // "matrix-versa"
    public double? FactorToBase { get; set; }     // weight here = base weight × factor (40 kg base → 25 kg here: 0.62). See §9
    public int FactorSampleSize { get; set; }
}

public class Assignment       // Which profile was used for an exercise in a workout
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string HevyWorkoutId { get; set; } = "";
    public int ExerciseIndex { get; set; }        // position of the exercise in the workout
    public Guid ProfileId { get; set; }
    public AssignmentSource Source { get; set; }  // Tag, Manual, GymDefault, Detected
}

public enum AssignmentSource { Tag, Manual, GymDefault, Detected }

public class NoteWrite        // Log of every note Calibra changed in Hevy, for undo and auditing
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string HevyWorkoutId { get; set; } = "";
    public int ExerciseIndex { get; set; }
    public string OriginalNote { get; set; } = "";
    public string NewNote { get; set; } = "";
    public DateTimeOffset WrittenAt { get; set; }
    public DateTimeOffset? RevertedAt { get; set; }
}

public class Gym              // Post-MVP
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Name { get; set; } = "";
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
}
```

Synced workouts can be cached so charts load fast, but they can always be rebuilt from Hevy.

## 8. Tag rules

- Format: `#brand:{name}`, where the name is words joined by hyphens: `#brand:matrix`, `#brand:matrix-versa`, `#brand:vivagym`.
- Only `#brand:` tags count. Plain hashtags such as `#pr` or `#matrix` are left alone.
- Regex: `#brand:([\p{L}\p{N}]+(?:-[\p{L}\p{N}]+)*)`, case-insensitive. The value is stored lower-case without accents and without the prefix.
- If a note has several tags, the first one matching a profile is used.
- Unknown tags show up in Review: "Is `#brand:matrx` Matrix?" (fuzzy matching to avoid duplicates from typos).
- A typo can be kept as an alias from Review: `#brand:matrx` counts as `#brand:matrix`.

## 9. Conversion factor

1. For each session and profile, compute the **estimated 1RM** of the best working set (Epley: `weight × (1 + reps / 30)`), ignoring warm-ups and sets above ~15 reps.
2. Compare sessions from both profiles within a **nearby time window** (e.g. ±4 weeks) so strength levels are comparable.
3. `factor = median(e1RM of the profile) / median(e1RM of the base profile)`. So `weight on the profile ≈ base weight × factor` (40 kg base and 25 kg on Matrix → factor 0.62).
4. **Confidence** based on sample size: <3 sessions = rough, 3–5 = fair, ≥6 = solid. Always show it.
5. Recompute on every sync.

Notes:
- The factor depends on the exercise, not just the machine (grip, high or low pulley...). The factor of another exercise on the same machine can be used as a starting point.
- On lever or cam machines resistance changes across the range of motion, so the factor is always an approximation.

## 10. Change detection in past history

For each machine exercise:

1. Build a time series of e1RM per session.
2. Look for **sudden jumps** (e.g. a drop or rise >20 % versus the median of the previous 4 sessions that persists afterwards).
3. If several machine exercises jump **on the same date**, suggest "gym change".
4. If an exercise alternates between two weight levels, suggest "two machines in the same gym".
5. The user always confirms; nothing is split without their approval.

## 11. Hevy API integration

Checked against the OpenAPI spec and docs at developers.hevy.com (December 2026).

| Use | Endpoint | Scope |
|---|---|---|
| Workout history | `GET /v1/workouts` (max 10 per page) | `read-workout` |
| Changes since last sync | `GET /v1/workouts/events?since=` (updated and deleted) | `read-workout` |
| Exercises and equipment | `GET /v1/exercise_templates` (max 100 per page) | `read-exercise` |
| Write tags into exercise notes | `GET /v1/workouts/{id}` + `PUT /v1/workouts/{id}` | `modify-workout` |
| New workout saved | App webhook `workout.created`, signed `Hevy-Signature: sha256=HMAC(body, client secret)` | — |
| Routines (post-MVP) | `GET /v1/routines`, `PUT /v1/routines/{id}` | `modify-routine` |

What the API showed:

- **`PUT /v1/workouts/{id}` replaces the whole workout**: the body is the same as for creating one (title, description, times, `is_private`, exercises with sets). Calibra rebuilds it from a fresh `GET`.
- **Exercise notes are `pinned_notes`** (a list; `notes` is the deprecated joined string). Sending `pinned_notes` replaces that exercise's notes, so every exercise's notes are sent back.
- **`is_private` is not in the GET response.** If it is missing, an update would use the default (public). Calibra copies it when present and otherwise asks the user to acknowledge this before writing.
- **Media and `routine_id` have no field in the PUT body.** Calibra skips workouts with photos or videos. Whether the routine link survives an update is still to be checked with a real account.
- Tokens: access token valid 1 hour; each refresh token works once. Hevy Pro is not needed for OAuth apps or app webhooks.
- Rate limits: 1,000 requests per 5 minutes per IP address (shared by every user of the server); 429 has no `Retry-After`.
- Never commit keys, secrets or tokens to the repository.

### 11.1 Safe write rules

1. **Confirmed only:** write only after the user confirms in Calibra.
2. **Fresh read:** fetch the workout from Hevy right before writing, never from the cache, build the update from that copy, and skip an exercise if it no longer matches (it was edited in Hevy).
3. **Touch only the note:** copy every other field back unchanged (sets, set types, RPE, superset ids, dates, title, description...).
4. **Idempotent:** if the note already has the tag, do nothing; if it has another Calibra tag, replace only that tag.
5. **Log before writing:** store a `NoteWrite` with the original note so the change can be undone.
6. **Round-trip tests:** with recorded real workouts, check that read → change note → write leaves everything except the note identical.
7. **Rate limits:** bulk writes go through a queue with throttling and retries.

## 12. Checks before starting

- [x] Read the Hevy Labs **rules**: one main category per project, judges test with their own accounts, 10 accounts until the integration review.
- [ ] Read Hevy's **developer terms** (including whether extensions on hevy.com are allowed).
- [ ] Register the **OAuth app** in the developer portal (see Quick start) and apply for the integration review early.
- [x] Confirm whether OAuth access requires users to have Hevy Pro: it does not.
- [ ] Test in the app: are routine notes and pinned notes visible while training? Are they saved with the workout? Are they returned by the API?
- [ ] Check what the API returns for exercise notes containing `#tags` (with a real account).
- [x] Check the workout update endpoint: it replaces the whole workout (see §11).
- [ ] With a real account: does a PUT keep the routine link and privacy? Write to a test workout first.
- [x] Check the exact name of the write scope: `modify-workout`.

## 13. Plan

| Dates | Goal |
|---|---|
| 20–23 Dec | Checks (§12), OAuth app registered, project scaffolded, Hevy sign-in and first sync. |
| 24–30 Dec | Data model, Brands section, tag parser, profiles and assignments. Exercise page with tabs. |
| 31 Dec – 5 Jan | Conversion factors, unified view, converter and change detection. Review screen. |
| 6–8 Jan | Demo mode, mobile polish, Spanish translation, submission texts and short video. |
| 9–16 Jan | Buffer: tests with other accounts, fixes and form submission. **Don't leave it for the last day.** |

## 14. Hevy Labs submission

Based on published information (confirm in the official rules):

- [ ] An OAuth app the judges can use with **their own Hevy accounts**.
- [ ] Clear first-run instructions for someone who has never seen the project.
- [ ] A working link or installation instructions.
- [ ] An explanation of how to try the main feature (demo).
- [ ] Integration review completed in the developer portal, if required.
- [ ] Official submission form sent.
- [ ] No private keys, secrets or tokens in the submission.

**Target categories:** *Niche solution* and *Utility*.

**Pitch for the judges:** *"Build the thing you wish Hevy had"*: a per-exercise machine selector that many lifters miss, built from the outside with the API.

## 15. Risks

| Risk | Mitigation |
|---|---|
| Users forget to tag | Default profile + weight-based detection + Review screen. |
| Information only visible in a separate web app | Post-MVP: write the suggested weight into Hevy routine notes. |
| Unreliable factors with little data | Show confidence and seed with the factor of another exercise on the same machine. |
| Hevy API changes | Isolated access layer (`IHevyClient`) and tests with recorded data. |
| A write corrupts a user's workout | Safe write rules (§11.1): confirmation, fresh read, only the note changes, round-trip tests, `NoteWrite` log with undo. |
| Users hesitate to grant write access | Clear explanation on sign-in of what is written and when; nothing is written without confirmation. |
| An update makes a private workout public | Copy `is_private` when Hevy returns it; otherwise the user must acknowledge it in the write dialog. |
| An update drops photos or videos | Workouts with media are skipped. |
| Hevy builds it into the app | For the competition this is a plus: it proves the need is real. |

## 16. Repository structure

```
/client                   # Angular app (builds into src/Calibra.Web/wwwroot)
  src/app/core/           # API client, session, models
  src/app/pages/          # Welcome, Exercises, Exercise, Review, Converter, Machines, Settings
  src/app/shared/         # Chart, profile dialog, write-to-Hevy dialog
/src
  Calibra.Core/           # Domain: tags, note editing, e1RM, factors, change detection, demo data
  Calibra.Infrastructure/ # EF Core, Hevy API client, OAuth tokens, sync, analysis, tag writer
  Calibra.Web/            # ASP.NET Core host: auth, JSON API, webhook, static client
/tests
  Calibra.Core.Tests/     # Domain tests and Hevy PUT body round trip
/mockups                  # Native feature proposal: edited Hevy screenshots (src/ has the HTML overlays)
Dockerfile
README.md
```

## 17. Proposal: machine per exercise inside Hevy

Calibra works around a gap with note tags. Inside Hevy itself the fix is small: each exercise entry in a workout gets an optional, nullable link to one of the user's machines (a machine has a name and an optional brand). Nothing changes for anyone who never picks one.

![Machine per exercise in Hevy, in five steps](mockups/storyboard.png)

1. **New "Machine" button** next to Rest and Note. Nothing is selected by default.
2. **Pick the machine** from your saved machines, or add a new one with its brand.
3. **Tagged in the workout.** "Previous" shows the last session on this same machine, so the suggested weight makes sense.
4. **Unfiltered history.** "All" shows everything, as today, including sessions with no machine.
5. **Filtered by machine.** Chart and records from that machine's sessions only.

The single screens are in [`mockups/`](mockups/) (`step-1.png` to `step-5.png`). To change them, edit `mockups/src/screens.html` and run `sh mockups/src/export.sh`.

---

*Independent project, not affiliated with Hevy.*
