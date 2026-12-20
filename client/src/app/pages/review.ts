import { Component, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, errorMessage } from '../core/api';
import { fmtDate, fmtKg, fmtPercent } from '../core/format';
import { Alternation, OccRef, Profile, Review, Step, UnknownTag, Uncertain, WriteItem } from '../core/models';
import { Session } from '../core/session';
import { ProfileDialog } from '../shared/profile-dialog';
import { WriteDialog } from '../shared/write-dialog';

@Component({
  selector: 'app-review',
  imports: [RouterLink],
  template: `
    <main class="container">
      <div class="page-head">
        <div>
          <h1>Review</h1>
          <p class="muted">Calibra never splits your history on its own. Confirm what it found, or dismiss it.</p>
        </div>
      </div>
      @if (error()) { <div class="banner danger">{{ error() }}</div> }

      @if (data(); as r) {
        @if (r.count === 0) {
          <div class="card empty">
            <p><strong>Nothing to review.</strong> No machine changes or unusual sessions.</p>
            <p class="small">When you use a different machine, add its tag (like <span class="tag">#matrix</span>) to the exercise note in Hevy.</p>
            <a class="btn" routerLink="/">Back to exercises</a>
          </div>
        }

        <div class="findings">
          @for (g of r.gymChanges; track g.key) {
            <section class="finding big">
              <p class="kind">{{ g.steps.length }} machines changed on the same days</p>
              <h2>Did you change gyms around {{ fmtDate(g.date) }}?</h2>
              <p class="small muted">These exercises jumped together and stayed there. That usually means different machines, not a sudden change in strength.</p>
              <table class="changes">
                <thead><tr><th>Exercise</th><th class="num">Before</th><th class="num">After</th><th class="num">Change</th></tr></thead>
                <tbody>
                  @for (s of g.steps; track s.key) {
                    <tr>
                      <td><a [routerLink]="['/exercise', s.templateId]">{{ s.exerciseTitle }}</a></td>
                      <td class="num">{{ fmtKg(s.levelBefore) }}</td>
                      <td class="num">{{ fmtKg(s.levelAfter) }}</td>
                      <td class="num"><span class="delta" [class.down]="s.ratio < 1">{{ pct(s.ratio) }}</span></td>
                    </tr>
                  }
                </tbody>
              </table>
              <p class="small muted">Estimated 1RM, typical level before and after.</p>
              <div class="actions">
                <button class="btn primary" (click)="acceptSteps(g.steps, 'after', 'New gym', g.date)">Yes, name the new machines</button>
                <button class="btn" (click)="acceptSteps(g.steps, 'before', 'Old gym', g.date)">The old ones were different</button>
                <button class="btn ghost" (click)="dismiss(g.key)">No, dismiss</button>
              </div>
            </section>
          }

          @for (s of r.steps; track s.key) {
            <section class="finding">
              <p class="kind">{{ s.ratio < 1 ? 'Lasting drop' : 'Lasting jump' }} <span class="delta" [class.down]="s.ratio < 1">{{ pct(s.ratio) }}</span></p>
              <h2>{{ s.exerciseTitle }} since {{ fmtDate(s.firstAfter) }}</h2>
              <p class="small muted">Estimated 1RM went from about {{ fmtKg(s.levelBefore) }} to {{ fmtKg(s.levelAfter) }} and stayed there for {{ s.after.length }} sessions. A different machine?</p>
              <div class="actions">
                <button class="btn primary" (click)="acceptSteps([s], 'after', '', s.firstAfter)">Yes, name the machine since then</button>
                <button class="btn" (click)="acceptSteps([s], 'before', '', s.firstAfter)">The earlier one was different</button>
                <button class="btn ghost" (click)="dismiss(s.key)">Real change, dismiss</button>
              </div>
            </section>
          }

          @for (a of r.alternations; track a.key) {
            <section class="finding">
              <p class="kind">Two levels, back and forth</p>
              <h2>{{ a.exerciseTitle }}: two machines?</h2>
              <p class="small muted">
                Your sessions alternate between about {{ fmtKg(a.lowLevel) }} ({{ a.low.length }} sessions)
                and about {{ fmtKg(a.highLevel) }} ({{ a.high.length }} sessions) estimated 1RM. That looks like two machines in the same gym.
              </p>
              <div class="actions">
                <button class="btn primary" (click)="acceptAlternation(a, 'low')">The lighter sessions are another machine</button>
                <button class="btn" (click)="acceptAlternation(a, 'high')">The heavier ones are</button>
                <button class="btn ghost" (click)="dismiss(a.key)">Dismiss</button>
              </div>
            </section>
          }

          @for (t of r.unknownTags; track t.key) {
            <section class="finding">
              <p class="kind">New tag in your notes</p>
              <h2><span class="tag">#{{ t.tag }}</span> in {{ t.occurrences.length }} note{{ t.occurrences.length === 1 ? '' : 's' }} of {{ t.exerciseTitle }}</h2>
              <p class="small muted">
                @if (t.closestTag) { Did you mean <span class="tag">#{{ t.closestTag }}</span>? }
                @else if (t.sameTagProfileName) { You already use this tag for "{{ t.sameTagProfileName }}" on another exercise. }
                @else { This tag is not a machine profile yet. Last used {{ fmtDate(last(t.occurrences)) }}. }
              </p>
              <div class="actions">
                @if (t.closestTag) {
                  <button class="btn primary" (click)="alias(t)">Treat #{{ t.tag }} as #{{ t.closestTag }}</button>
                }
                <button class="btn" [class.primary]="!t.closestTag" (click)="createFromTag(t)">Create a machine for #{{ t.tag }}</button>
                <button class="btn ghost" (click)="dismiss(t.key)">Not a machine</button>
              </div>
            </section>
          }

          @if (r.uncertain.length) {
            <section class="finding">
              <p class="kind">{{ r.uncertain.length }} session{{ r.uncertain.length === 1 ? '' : 's' }}</p>
              <h2>Unusual weights</h2>
              <p class="small muted">These sessions are far from normal for the machine they are on. Wrong machine, or just a different day?</p>
              <div class="rack unc">
                @for (u of r.uncertain; track u.key) {
                  <div class="unc-row">
                    <div class="grow">
                      <a [routerLink]="['/exercise', u.templateId]">{{ u.exerciseTitle }}</a>, {{ fmtDate(u.date) }}
                      <div class="small muted">Estimated 1RM {{ fmtKg(u.e1Rm) }}. Usual on {{ u.currentProfileName }}: about {{ fmtKg(u.expected) }}.</div>
                    </div>
                    <div class="row">
                      @if (u.suggestedProfileName) {
                        <button class="btn small primary" (click)="moveUncertain(u)">Move to {{ u.suggestedProfileName }}</button>
                      }
                      <button class="btn small ghost" (click)="dismiss(u.key)">It's correct</button>
                    </div>
                  </div>
                }
              </div>
            </section>
          }
        </div>
      } @else if (!error()) {
        <p class="muted">Looking for changes…</p>
      }
    </main>
  `,
  styles: `
    .findings { display: flex; flex-direction: column; gap: 16px; }
    .finding { background: var(--plate); border: 1px solid var(--line); border-left: 4px solid var(--pin); border-radius: 0 var(--r) var(--r) 0; padding: 18px 20px; }
    .finding h2 { margin: 2px 0 6px; }
    .kind { margin: 0; font-size: 13px; font-weight: 650; color: var(--steel); display: flex; gap: 8px; align-items: center; }
    .delta { font-variation-settings: var(--narrow); font-weight: 750; font-size: 15px; color: var(--go); font-variant-numeric: tabular-nums; }
    .delta.down { color: var(--signal); }
    .changes { margin: 12px 0 4px; }
    .changes td.num { font-variant-numeric: tabular-nums; }
    .actions { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 14px; }
    .unc { margin-top: 12px; }
    .unc-row { display: flex; gap: 12px; align-items: center; justify-content: space-between; flex-wrap: wrap; padding: 10px 14px; }
  `,
})
export class ReviewPage {
  private api = inject(Api);
  private session = inject(Session);
  private profileDialog = inject(ProfileDialog);
  private writeDialog = inject(WriteDialog);

  readonly data = signal<Review | null>(null);
  readonly error = signal<string | null>(null);
  fmtDate = fmtDate;
  fmtKg = fmtKg;
  pct = fmtPercent;

  constructor() {
    effect(() => {
      this.session.version();
      this.api.review().then(r => this.data.set(r)).catch(e => this.error.set(errorMessage(e)));
    });
  }

  last(o: OccRef[]) { return o.reduce((a, b) => (a.date > b.date ? a : b)).date; }

  private items(refs: OccRef[]): WriteItem[] {
    return refs.map(r => ({ workoutId: r.workoutId, exerciseIndex: r.exerciseIndex }));
  }

  /** Create profiles (one per exercise) and move the chosen side of each change to them. */
  async acceptSteps(steps: Step[], side: 'before' | 'after', name: string, date: string) {
    const created = await this.profileDialog.open({
      templateIds: [...new Set(steps.map(s => s.templateId))],
      heading: side === 'after' ? `Machines used since ${fmtDate(date)}` : `Machines used before ${fmtDate(date)}`,
      intro: steps.length > 1
        ? `Calibra creates this profile for each of the ${steps.length} exercises and moves their sessions ${side === 'after' ? 'from that date on' : 'before that date'} to it. You can rename a single exercise's profile later (e.g. one machine is Matrix, another Technogym).`
        : `The sessions ${side === 'after' ? 'from that date on' : 'before that date'} move to this profile. The rest stay on the base profile.`,
      name,
      confirmLabel: 'Create and move sessions',
    });
    if (!created) return;
    await this.moveTo(created, steps.map(s => ({ templateId: s.templateId, refs: side === 'after' ? s.after : s.before })));
  }

  async acceptAlternation(a: Alternation, side: 'low' | 'high') {
    const created = await this.profileDialog.open({
      templateIds: [a.templateId],
      heading: `The ${side === 'low' ? 'lighter' : 'heavier'} machine for ${a.exerciseTitle}`,
      intro: `${(side === 'low' ? a.low : a.high).length} sessions move to this profile. The others stay on the base profile.`,
      confirmLabel: 'Create and move sessions',
    });
    if (!created) return;
    await this.moveTo(created, [{ templateId: a.templateId, refs: side === 'low' ? a.low : a.high }]);
  }

  private async moveTo(profiles: Profile[], groups: { templateId: string; refs: OccRef[] }[]) {
    try {
      const needsWrite: WriteItem[] = [];
      for (const g of groups) {
        const p = profiles.find(x => x.templateId === g.templateId);
        if (!p) continue;
        const r = await this.api.assign(this.items(g.refs), p.id);
        needsWrite.push(...r.needsWrite);
      }
      this.session.changed();
      if (needsWrite.length) this.writeDialog.open(needsWrite);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  async createFromTag(t: UnknownTag) {
    const brand = t.tag.split('-')[0];
    await this.profileDialog.open({
      templateIds: [t.templateId],
      heading: `Machine profile for #${t.tag}`,
      intro: `Sessions whose note has #${t.tag} will belong to this profile. The tag is already in Hevy, so nothing needs to be written.`,
      brand: brand.charAt(0).toUpperCase() + brand.slice(1),
      tag: t.tag,
    });
  }

  async alias(t: UnknownTag) {
    try {
      await this.api.addAlias(t.tag, t.closestTag!);
      this.session.changed();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  async moveUncertain(u: Uncertain) {
    try {
      const r = await this.api.assign([{ workoutId: u.workoutId, exerciseIndex: u.exerciseIndex }], u.suggestedProfileId);
      this.session.changed();
      if (r.needsWrite.length) this.writeDialog.open(r.needsWrite);
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  async dismiss(key: string) {
    try {
      await this.api.dismiss(key);
      this.session.changed();
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }
}
