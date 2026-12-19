# Calibra

> **Same lift, different machine.** Brand and model profiles for your Hevy exercises, so switching machines or gyms never corrupts your training history.

Built for **Hevy Labs** (First Edition, 2026). Submissions close **16 January 2027, 23:59 PST**.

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

You train in Hevy as usual. When you use a machine other than your usual one, add a tag to the **exercise note**:

```
#matrix
#matrix-versa
#hammer-select
```

On sync, Calibra reads the notes through the API and assigns each exercise to the right profile.

### 3.2 How the profile is chosen (in order of priority)

1. **Tag in the note** (`#matrix`): always wins.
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
- **Bulk apply with preview.** "Apply `#matrix` to the 23 detected sessions" shows the list of changes before writing.
- **Only the note changes.** The tag is appended to the existing note text; sets, weights, reps and everything else stay exactly as they were.
- **Undo.** Calibra keeps the original note and can restore it.

Because the tag ends up in Hevy, the next sync reads it like any other tag: Hevy stays the source of truth.

## 4. Features

### MVP (competition)

- [ ] Sign in with Hevy (OAuth) and sync workout history.
- [ ] Read `#brand[-model]` tags from exercise notes.
- [ ] **Brands section:** preloaded list of common brands, models, and the option to add your own.
- [ ] Per-exercise profiles: base + specific, linked to a brand, model or a particular machine.
- [ ] Exercise page: tabs per profile, chart, history and real PRs.
- [ ] Unified view: one continuous progress line, converted with the factors.
- [ ] Conversion factor between profiles, with a confidence level.
- [ ] Converter: "40 kg on X → start with ~25 kg on Y".
- [ ] Detection of machine or gym changes in past history.
- [ ] Review screen for uncertain sessions, with one-tap reassignment.
- [ ] Write confirmed tags into Hevy exercise notes (single or bulk with preview, with undo).
- [ ] Demo mode with sample data for users without history.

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
   [user] ───── web/PWA ──────► │   Blazor / Razor     │
                                └─────────┬────────────┘
                                          │ EF Core
                                    ┌─────▼─────┐
                                    │ Database  │
                                    └───────────┘
```

**Proposed stack**

- **Backend:** ASP.NET Core (latest LTS version of .NET).
- **Frontend:** Blazor (Server or WebAssembly) or Razor Pages, installable as a PWA.
- **Data:** EF Core + PostgreSQL or SQL Server (SQLite for development).
- **Sync:** a `BackgroundService` that fetches new or updated workouts.
- **Charts:** a Blazor chart library or a lightweight JS component.
- **Localisation:** English by default, Spanish via `.resx` resources.
- **Hosting:** any HTTPS host (Azure App Service, Railway, Fly.io, a VPS...).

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

- Format: `#brand`, `#brand-model` or `#brand-model-machine`.
- Suggested regex: `#([\p{L}0-9]+(?:-[\p{L}0-9]+)*)`, case-insensitive.
- If a note has several tags, the first one matching a profile is used.
- Unknown tags show up in Review: "Is `#matrx` Matrix?" (fuzzy matching to avoid duplicates from typos).
- Users can define aliases: `#mtx` → Matrix.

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

> Verify everything against the official documentation (developers.hevy.com) before coding.

| Use | Endpoint (indicative) |
|---|---|
| Workout history | `GET /v1/workouts` (paginated) |
| Changes since last sync | `GET /v1/workouts/events` |
| Exercises and names | `GET /v1/exercise_templates` |
| History of one exercise | `GET /v1/exercise_history/{exerciseTemplateId}` |
| Write tags into exercise notes | `GET /v1/workouts/{id}` + `PUT /v1/workouts/{id}` |
| Routines (post-MVP) | `GET /v1/routines`, `PUT /v1/routines/{id}` |

Things to keep in mind:

- **Routine updates replace the whole routine**: send every exercise and set, or they are lost. Assume the same for workout updates until the documentation proves otherwise.
- Rest time is set **per exercise**, not per set.
- There are no delete endpoints: design everything to be idempotent.
- Scopes: the MVP needs **read and write workouts**, because confirmed tags are written into exercise notes. Explain why on the sign-in screen: *"Calibra only adds the machine tag to an exercise note when you confirm it."*
- Never commit keys, secrets or tokens to the repository.

### 11.1 Safe write rules

1. **Confirmed only:** write only after the user confirms in Calibra.
2. **Fresh read:** fetch the workout from Hevy right before writing, never from the cache, and abort if it changed since the last sync (`updated_at`).
3. **Touch only the note:** copy every other field back unchanged (sets, set types, RPE, superset ids, dates, title, description...).
4. **Idempotent:** if the note already has the tag, do nothing; if it has another Calibra tag, replace only that tag.
5. **Log before writing:** store a `NoteWrite` with the original note so the change can be undone.
6. **Round-trip tests:** with recorded real workouts, check that read → change note → write leaves everything except the note identical.
7. **Rate limits:** bulk writes go through a queue with throttling and retries.

## 12. Checks before starting

- [ ] Read the Hevy Labs **rules**: eligible countries, project ownership, AI usage, categories.
- [ ] Read Hevy's **developer terms** (including whether extensions on hevy.com are allowed).
- [ ] Register the **OAuth app** in the developer portal and check whether an integration review is required (request it early).
- [ ] Confirm whether OAuth access requires users to have Hevy Pro.
- [ ] Test in the app: are routine notes and pinned notes visible while training? Are they saved with the workout? Are they returned by the API?
- [ ] Check what the API returns for exercise notes containing `#tags`.
- [ ] Check the workout update endpoint: does it replace the whole workout? Which fields does it accept? Is anything lost on a round trip?
- [ ] Check the exact name of the write scope and whether it affects the integration review.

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
| Hevy builds it into the app | For the competition this is a plus: it proves the need is real. |

## 16. Repository structure (proposal)

```
/src
  Calibra.Web/            # Blazor/Razor, PWA
  Calibra.Core/           # Domain: profiles, tags, factors, change detection
  Calibra.Infrastructure/ # EF Core, Hevy API client, OAuth
/tests
  Calibra.Core.Tests/     # Tag parser, factors, change detection
/docs
  screenshots/
README.md
README.es.md
```

---

*Independent project, not affiliated with Hevy.*
