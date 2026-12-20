import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Api, errorMessage } from '../core/api';
import { confidenceLabel, fmtDate, fmtFactor, fmtKg } from '../core/format';
import { ExerciseDetail, ProfileSummary, Session as TrainingSession, WriteItem } from '../core/models';
import { Session } from '../core/session';
import { Chart, ChartSeries, seriesColor } from '../shared/chart';
import { ProfileDialog } from '../shared/profile-dialog';
import { WriteDialog } from '../shared/write-dialog';

const ALL = 'all';
const BASE = 'base';

@Component({
  selector: 'app-exercise',
  imports: [RouterLink, Chart, FormsModule],
  template: `
    <main class="container">
      <a routerLink="/" class="back small">All exercises</a>
      @if (error()) { <div class="banner danger">{{ error() }}</div> }

      @if (data(); as d) {
        <div class="page-head">
          <div>
            <h1>{{ d.title }}</h1>
            <p class="muted">{{ d.sessions.length }} sessions on {{ d.profiles.length }} machine{{ d.profiles.length === 1 ? '' : 's' }}</p>
          </div>
          <button class="btn" (click)="newProfile()">Add a machine</button>
        </div>

        <div class="tabs" role="tablist">
          <button role="tab" [class.active]="tab() === ALL" (click)="tab.set(ALL)">All machines</button>
          @for (p of d.profiles; track p.id; let i = $index) {
            <button role="tab" [class.active]="tab() === key(p)" (click)="tab.set(key(p))">
              <span class="dot" [style.background]="color(i)"></span>{{ p.name }}
              <span class="n">{{ p.sessionCount }}</span>
            </button>
          }
        </div>

        @if (tab() === ALL) {
          <div class="plates">
            @for (p of d.profiles; track p.id; let i = $index) {
              @if (p.sessionCount > 0 || p.id) {
                <button class="plate-tag pick" [style.--c]="color(i)" (click)="tab.set(key(p))">
                  <span class="name">{{ p.name }}@if (p.tag) {<span class="tag">#{{ p.tag }}</span>}</span>
                  <span class="meta">best {{ fmtKg(p.bestWeight) }}@if (p.bestWeightReps) { for {{ p.bestWeightReps }} }</span>
                  @if (p.id) {
                    <span class="meta">{{ p.factor ? fmtFactor(p.factor) + ' vs base, ' + conf[p.confidence] : 'no factor yet' }}</span>
                  } @else {
                    <span class="meta">base machine</span>
                  }
                </button>
              }
            }
          </div>

          <section class="card">
            <h2>One progress line</h2>
            <p class="small muted">Estimated 1RM, with every machine converted to the base machine.</p>
            <app-chart [series]="unifiedSeries()" />
            @if (missingFactors() > 0) {
              <p class="small muted">{{ missingFactors() }} session{{ missingFactors() === 1 ? ' is' : 's are' }} left out because their machine has no factor yet.</p>
            }
          </section>
        } @else if (selected(); as p) {
          <section class="card profile" [style.--c]="color(d.profiles.indexOf(p))">
            <div class="row between">
              <div>
                <h2>{{ p.name }}@if (p.tag) { <span class="tag">#{{ p.tag }}</span> }</h2>
                @if (p.brand || p.model) { <p class="small muted">{{ p.brand }} {{ p.model }}</p> }
              </div>
              @if (p.id) {
                <div class="row">
                  <button class="btn small" (click)="rename(p)">Rename</button>
                  <button class="btn small danger" (click)="remove(p)">Delete</button>
                </div>
              }
            </div>

            <dl class="stats">
              <div class="stat"><dd class="value">{{ p.sessionCount }}</dd><dt class="label">sessions</dt></div>
              <div class="stat"><dd class="value">{{ fmtKg(p.bestWeight) }}</dd><dt class="label">heaviest set{{ p.bestWeightReps ? ', ' + p.bestWeightReps + ' reps' : '' }}</dt></div>
              <div class="stat"><dd class="value">{{ fmtKg(p.bestE1Rm) }}</dd><dt class="label">best estimated 1RM</dt></div>
              <div class="stat"><dd class="value">{{ fmtKg(p.lastWeight) }}</dd><dt class="label">last time, {{ fmtDate(p.lastDate, true) }}</dt></div>
              @if (p.id) {
                <div class="stat"><dd class="value">{{ fmtFactor(p.factor) }}</dd>
                  <dt class="label">vs base, {{ conf[p.confidence] }}{{ p.sampleSize ? ' (' + p.sampleSize + ' sessions)' : '' }}</dt></div>
              }
            </dl>

            @if (p.id && p.factor) {
              <p class="small muted">
                {{ factorExplanation(p) }}
                40 kg on the base machine is about <strong>{{ fmtKg(40 * p.factor, 1) }}</strong> here.
              </p>
            } @else if (p.id) {
              <p class="small muted">No factor yet. Calibra needs sessions on both this machine and the base machine.</p>
            }

            <app-chart [series]="profileSeries()" />
          </section>
        }

        <section class="card">
          <div class="row between sessions-head">
            <h2>Sessions</h2>
            @if (checked().size > 0) {
              <div class="row small bulk">
                <span>Move {{ checked().size }} selected to</span>
                <select [ngModel]="bulkTarget()" (ngModelChange)="bulkTarget.set($event)" aria-label="Target machine">
                  @for (p of d.profiles; track p.id) { <option [value]="key(p)">{{ p.name }}</option> }
                </select>
                <button class="btn small primary" (click)="assign([...checked()], bulkTarget())">Move</button>
                <button class="btn small ghost" (click)="clearChecked()">Clear</button>
              </div>
            }
          </div>
          <div class="table-wrap">
            <table>
              <thead>
                <tr>
                  <th class="cb"><input type="checkbox" aria-label="Select all" [checked]="allChecked()" (change)="toggleAll($any($event.target).checked)" /></th>
                  <th>Date</th>
                  <th class="num">Top set</th>
                  <th class="num">e1RM</th>
                  <th>Machine</th>
                  <th>Note</th>
                </tr>
              </thead>
              <tbody>
                @for (s of visibleSessions(); track s.workoutId + s.exerciseIndex) {
                  <tr [class.flag]="s.uncertain">
                    <td class="cb"><input type="checkbox" [checked]="checked().has(id(s))" (change)="toggle(s)" aria-label="Select session" /></td>
                    <td class="small">{{ fmtDate(s.date) }}<br /><span class="muted">{{ s.workoutTitle }}</span></td>
                    <td class="num">@if (s.topWeight) { <strong>{{ s.topWeight }}</strong> <span class="muted">for {{ s.topReps }}</span> } @else { <span class="muted">none</span> }</td>
                    <td class="num">{{ s.e1Rm ?? '' }}</td>
                    <td>
                      <select [ngModel]="s.profileId ?? BASE" (ngModelChange)="assign([id(s)], $event)" [attr.aria-label]="'Machine for ' + fmtDate(s.date)">
                        @for (p of d.profiles; track p.id) { <option [value]="key(p)">{{ p.name }}</option> }
                      </select>
                      <div class="marks">
                        @if (s.source === 'tag') { <span class="chip ok">from tag</span> }
                        @if (s.source === 'manual' || s.source === 'detected') { <span class="chip">set in Calibra</span> }
                        @if (s.pendingWrite) { <span class="chip accent" title="The tag is not in the Hevy note yet">not in Hevy yet</span> }
                        @if (s.uncertain) { <span class="chip warn" [title]="'Expected about ' + s.expected + ' kg e1RM'">unusual weight</span> }
                      </div>
                    </td>
                    <td class="small muted note">{{ s.notes.join(' / ') }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          @if (sessionsForTab().length > limit()) {
            <button class="btn small ghost" (click)="limit.set(limit() + 50)">Show 50 more</button>
          }
        </section>
      } @else if (!error()) {
        <p class="muted">Loading…</p>
      }
    </main>
  `,
  styles: `
    .back { display: inline-block; margin-bottom: 12px; color: var(--steel); font-weight: 600; }
    .back::before { content: ""; display: inline-block; width: 7px; height: 7px; border-left: 2px solid currentColor; border-bottom: 2px solid currentColor; transform: rotate(45deg); margin-right: 6px; vertical-align: 1px; }
    .tabs .n { font-size: 12px; color: var(--steel); font-weight: 500; }
    .plates { display: flex; flex-wrap: wrap; gap: 8px; margin-bottom: 16px; }
    .pick { border-top: 0; border-right: 0; border-bottom: 0; font: inherit; color: inherit; text-align: left; cursor: pointer; }
    .pick:hover { background: var(--line); }
    h2 .tag, .profile .tag { font-size: 15px; font-weight: 600; color: var(--steel); margin-left: 8px; font-variation-settings: normal; }
    .profile { border-top: 4px solid var(--c); }
    .stats { display: flex; flex-wrap: wrap; gap: 16px 36px; margin: 16px 0; }
    .stats dd, .stats dt { margin: 0; }
    .stats .stat { flex-direction: column-reverse; justify-content: flex-end; }
    .sessions-head { margin-bottom: 8px; }
    .sessions-head h2 { margin: 0; }
    .bulk { flex-wrap: wrap; }
    th.cb, td.cb { width: 28px; }
    .marks { display: flex; gap: 4px; flex-wrap: wrap; margin-top: 4px; }
    tr.flag td { background: var(--pin-soft); }
    td.note { max-width: 220px; overflow-wrap: anywhere; }
    select { max-width: 180px; }
  `,
})
export class ExercisePage {
  readonly templateId = input.required<string>();
  private api = inject(Api);
  private session = inject(Session);
  private profileDialog = inject(ProfileDialog);
  private writeDialog = inject(WriteDialog);

  readonly ALL = ALL;
  readonly BASE = BASE;
  readonly conf = confidenceLabel;
  fmtDate = fmtDate;
  fmtKg = fmtKg;
  fmtFactor = fmtFactor;

  readonly data = signal<ExerciseDetail | null>(null);
  readonly error = signal<string | null>(null);
  readonly tab = signal<string>(ALL);
  readonly checked = signal(new Set<string>());
  readonly bulkTarget = signal<string>(BASE);
  readonly limit = signal(50);

  readonly selected = computed(() => this.data()?.profiles.find(p => this.key(p) === this.tab()) ?? null);

  readonly sessionsForTab = computed(() => {
    const d = this.data();
    if (!d) return [];
    const t = this.tab();
    if (t === ALL) return d.sessions;
    return d.sessions.filter(s => (s.profileId ?? BASE) === t);
  });
  readonly visibleSessions = computed(() => this.sessionsForTab().slice(0, this.limit()));
  readonly allChecked = computed(() => this.visibleSessions().length > 0 && this.visibleSessions().every(s => this.checked().has(this.id(s))));

  readonly unifiedSeries = computed<ChartSeries[]>(() => {
    const d = this.data();
    if (!d) return [];
    return d.profiles
      .map((p, i) => ({
        name: p.name,
        color: this.color(i),
        points: d.sessions
          .filter(s => (s.profileId ?? null) === p.id && s.baseEquivalent != null)
          .map(s => ({ date: s.date, value: s.baseEquivalent!, label: `${s.topWeight} × ${s.topReps} on ${p.name}` })),
      }))
      .filter(s => s.points.length > 0);
  });

  readonly missingFactors = computed(() => this.data()?.sessions.filter(s => s.e1Rm != null && s.baseEquivalent == null).length ?? 0);

  readonly profileSeries = computed<ChartSeries[]>(() => {
    const d = this.data();
    const p = this.selected();
    if (!d || !p) return [];
    const i = d.profiles.indexOf(p);
    const sessions = d.sessions.filter(s => (s.profileId ?? null) === p.id && s.topWeight != null);
    return [
      { name: 'Top set weight', color: this.color(i), points: sessions.map(s => ({ date: s.date, value: s.topWeight!, label: `${s.topReps} reps` })) },
      { name: 'Estimated 1RM', color: 'var(--steel)', dashed: true, points: sessions.map(s => ({ date: s.date, value: s.e1Rm! })) },
    ];
  });

  constructor() {
    effect(() => {
      const id = this.templateId();
      this.session.version();
      this.api.exercise(id).then(d => {
        this.data.set(d);
        if (this.tab() !== ALL && !d.profiles.some(p => this.key(p) === this.tab())) this.tab.set(ALL);
      }).catch(e => this.error.set(errorMessage(e)));
    });
  }

  key(p: ProfileSummary) { return p.id ?? BASE; }
  id(s: TrainingSession) { return `${s.workoutId}|${s.exerciseIndex}`; }
  color(i: number) { return seriesColor(i); }

  toggle(s: TrainingSession) {
    const next = new Set(this.checked());
    const k = this.id(s);
    if (next.has(k)) next.delete(k); else next.add(k);
    this.checked.set(next);
  }

  toggleAll(on: boolean) {
    const next = new Set(this.checked());
    for (const s of this.visibleSessions()) on ? next.add(this.id(s)) : next.delete(this.id(s));
    this.checked.set(next);
  }

  factorExplanation(p: ProfileSummary) {
    return p.method === 'overlap'
      ? `Compared with base sessions within four weeks of each other.`
      : `Compared the sessions just before and after you switched machines, so strength changes around the switch may affect it.`;
  }

  async assign(ids: string[], target: string) {
    const items: WriteItem[] = ids.map(i => {
      const [workoutId, idx] = i.split('|');
      return { workoutId, exerciseIndex: Number(idx) };
    });
    try {
      const r = await this.api.assign(items, target === BASE ? null : target);
      this.checked.set(new Set());
      this.session.changed();
      if (r.needsWrite.length) this.writeDialog.open(r.needsWrite);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  async newProfile() {
    const d = this.data();
    if (!d) return;
    const created = await this.profileDialog.open({
      templateIds: [d.templateId],
      heading: `New machine for ${d.title}`,
      intro: 'Create a profile for each machine you use for this exercise. Sessions stay on the base profile until you move them or tag them.',
    });
    if (created?.length) this.tab.set(created[0].id);
  }

  async rename(p: ProfileSummary) {
    const name = prompt('Profile name', p.name);
    if (name == null) return;
    const tag = prompt('Tag for Hevy notes (without #). Notes already written with the old tag keep working.', p.tag);
    if (tag == null) return;
    try {
      await this.api.updateProfile(p.id!, { name, tag });
      this.session.changed();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  async remove(p: ProfileSummary) {
    if (!confirm(`Delete the profile "${p.name}"? Its sessions go back to the base profile unless their note has another tag. Notes in Hevy are not changed.`)) return;
    try {
      await this.api.deleteProfile(p.id!);
      this.tab.set(ALL);
      this.session.changed();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  clearChecked() { this.checked.set(new Set()); }
}
