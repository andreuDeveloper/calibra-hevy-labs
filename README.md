# Calibra

> **Same lift, different machine.** Machine profiles for your Hevy exercises, so changing gyms or machines never corrupts your training history.

Built for **Hevy Labs** (First Edition, 2026).

**Try it: [calibra-hz83.onrender.com](https://calibra-hz83.onrender.com)**. Sign in with your Hevy account, or choose *Try it with sample workouts* to explore without one. **It runs as a Docker container on a free server, with a free database. Both sleep when idle, so waking them up can take up to a minute.**

<table>
  <tr>
    <td width="50%" valign="top"><a href="https://calibra-hz83.onrender.com"><img src="docs/screens/welcome.png" alt="Calibra welcome page"></a><br><b>Welcome.</b> Sign in with Hevy or try the sample workouts.</td>
    <td width="50%" valign="top"><a href="https://calibra-hz83.onrender.com"><img src="docs/screens/review.png" alt="Review screen with a detected gym change"></a><br><b>Review.</b> Calibra finds the jumps in your history and asks before splitting anything.</td>
  </tr>
  <tr>
    <td valign="top"><a href="https://calibra-hz83.onrender.com"><img src="docs/screens/exercises.png" alt="Machine exercises with their machines"></a><br><b>Exercises.</b> Every machine exercise with its machines, records and conversion factor.</td>
    <td valign="top"><a href="https://calibra-hz83.onrender.com"><img src="docs/screens/exercise.png" alt="Exercise page with one progress line across two machines"></a><br><b>Exercise.</b> Two machines joined into one progress line.</td>
  </tr>
</table>

*Screenshots from the sample workouts.*

## The problem

In Hevy, an exercise such as *Triceps Pushdown (Cable)* is a single exercise, no matter which machine you use. But every machine loads differently:

- You change gyms and 40 kg on the old cable becomes 25 kg on the new one.
- Your gym has two cable stations from different brands and you alternate between them.
- The gym replaces your usual machine with another brand.

As a result:

- **Mixed history:** the chart goes up and down without any real progress or regression.
- **Fake PRs:** a record set on a "lighter" machine is not a real record.
- **No reference point:** on a new machine you have no idea what weight to start with.

The usual workaround is to duplicate the exercise as a custom one with the brand in brackets. That clutters the app, breaks the continuity of your history and, on the free plan, runs into the custom exercise limit.

## The original idea: a machine per exercise, inside Hevy

The cleanest fix belongs in Hevy itself: each exercise in a workout gets an optional link to one of your machines. Nothing changes for anyone who never picks one.

<table>
  <tr>
    <td width="33%" valign="top"><img src="mockups/step-1.png" alt="Machine button in the workout screen"><br><b>1.</b> A <b>Machine</b> button next to Rest and Note. Nothing is selected by default.</td>
    <td width="33%" valign="top"><img src="mockups/step-2.png" alt="Machine picker"><br><b>2.</b> Pick one of your machines, or add a new one with its brand.</td>
    <td width="33%" valign="top"><img src="mockups/step-3.png" alt="Machine selected in the workout"><br><b>3.</b> "Previous" shows the last session on that same machine, so the suggested weight makes sense.</td>
  </tr>
  <tr>
    <td valign="top"><img src="mockups/step-4.png" alt="Exercise history with all machines"><br><b>4.</b> "All" shows the whole history, as today.</td>
    <td valign="top"><img src="mockups/step-5.png" alt="Exercise history filtered by machine"><br><b>5.</b> Or the chart and records of one machine only.</td>
    <td></td>
  </tr>
</table>

*Mockups drawn over Hevy screenshots. It is a proposal, not a Hevy feature.*

The public API can't add that field, but it can read and write the **exercise note**. So Calibra keeps the machine in the note as a tag, `#brand:matrix`, and does the rest outside Hevy.

## How Calibra works

1. **It reads your history.** After you sign in with Hevy, Calibra imports your workouts and looks only at exercises whose equipment is *Machine*.
2. **It spots the jumps.** Sudden drops or rises that last, like five machines going down the same week, become a suggestion on the **Review** screen: *"Did you change gyms around 3 March?"* It also flags exercises that alternate between two weight levels, unknown tags and single sessions with an unusual weight. Nothing is split until you confirm.
3. **You name the machine once.** "Matrix", "Hammer Select", "the cable by the window". Those sessions move to that machine, each machine keeps its own records, and Calibra offers to add `#brand:matrix` to the Hevy notes, with a preview of every change.

   ![Review screen: four machines jumped on the same day, and the dialog to name the new machine](docs/gym-change-detection.png)

4. **Progress reads true.** A conversion factor between machines (median estimated 1RM on each, from sessions close in time, shown with its confidence) joins them into one progress line. The **Converter** answers "40 kg on the old cable, what do I load here?".

   ![Exercise page: the base machine and Matrix joined into one progress line](docs/triceps.sample-hist.gif)

From then on, tagging a note in Hevy is enough: on the next sync the session goes to the right machine. If a session has no tag, it uses the machine you confirmed in Calibra, or the base exercise.

### Tags

- Format: `#brand:{name}`, words joined by hyphens: `#brand:matrix`, `#brand:matrix-versa`, `#brand:vivagym`. Case does not matter.
- Only `#brand:` tags count. Hashtags you already use, such as `#pr` or `#dropset`, are left alone.
- Tags you already wrote before using Calibra are found on the first sync and offered as new machines.
- A typo can be kept as an alias: `#brand:matrx` counts as `#brand:matrix`.

## Features

- Sign in with Hevy (OAuth) and automatic sync: full import, then changes only, webhooks and a periodic sync.
- Review screen: gym changes, two machines used alternately, unknown tags and unusual weights.
- Exercise page: chart per machine, one combined progress line, the best set on each machine and a session list where any session can be moved to another machine.
- Machines page and Converter.
- Writing tags into Hevy exercise notes, one or in bulk, always with a preview. A write history lets you undo one note or all of them.
- Demo mode with ten months of sample workouts, no Hevy account needed.
- English and Spanish, following the browser language.

## Is it safe to connect?

Calibra asks for write access to your workouts, so it is careful with it:

- **It only writes when you confirm**, and only the exercise note. Sets, weights, dates and everything else are sent back unchanged.
- **Fresh read first.** Right before writing it reads the workout from Hevy again, and skips it if it changed since the last sync or has photos or videos (the API can't keep them).
- **Every change is logged** with the original note, so it can be undone.
- **Your tokens stay on the server**, encrypted. The browser only gets a session cookie. Deleting your data in Calibra removes everything it stored.

Built with ASP.NET Core (.NET 10) and Angular, with SQLite or PostgreSQL. A server is needed because Hevy's sign-in requires a client secret.

## Run it yourself

**Requirements:** .NET SDK 10 and Node.js 22+.

```powershell
cd client; npm install; npx ng build; cd ..
dotnet run --project src/Calibra.Web --launch-profile http
```

Open http://localhost:5000 and choose **Try it with sample workouts**. The demo needs no Hevy account, and its "Hevy" is a local copy, so writing tags is safe to try.

To sign in with real Hevy accounts, create an OAuth app at [developers.hevy.com/apps](https://developers.hevy.com/apps) with the redirect URI `{your origin}/auth/callback` and the scopes `modify-workout` and `read-exercise`. Then store the credentials outside the repository:

```powershell
dotnet user-secrets --project src/Calibra.Web set "Hevy:ClientId" "<client id>"
```

```powershell
dotnet user-secrets --project src/Calibra.Web set "Hevy:ClientSecret" "<client secret>"
```

In production use the environment variables `Hevy__ClientId` and `Hevy__ClientSecret`. `docker build -t calibra .` builds everything and runs the tests. The container listens on port 8080 and keeps its data in `/data`.

The public instance runs on Render's free plan (`render.yaml`) with a free Neon Postgres database: set `Database__Provider=postgres` and `ConnectionStrings__Default` to the database URL. With Postgres the encryption keys are stored in the database too, so nothing depends on the container's disk. The free plan sleeps after 15 idle minutes, so the first page load can take up to a minute.

---

*Independent project, not affiliated with Hevy. [MIT License](LICENSE).*
