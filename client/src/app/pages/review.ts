import { Component, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, errorMessage } from '../core/api';
import { fmtDate, fmtKg, fmtPercent } from '../core/format';
import { Alternation, OccRef, Profile, Review, Step, UnknownTag, Uncertain, WriteItem } from '../core/models';
import { TPipe, TnPipe, t } from '../core/i18n';
import { Session } from '../core/session';
import { ProfileDialog, tagText } from '../shared/profile-dialog';
import { WriteDialog } from '../shared/write-dialog';

@Component({
  selector: 'app-review',
  imports: [RouterLink, TPipe, TnPipe],
  template: `
    <main class="container">
      <div class="page-head">
        <div>
          <h1>{{ 'Review' | t }}</h1>
          <p class="muted">{{ 'Calibra never splits your history on its own. Confirm what it found, or dismiss it.' | t }}</p>
        </div>
      </div>
      @if (error()) { <div class="banner danger">{{ error() }}</div> }

      @if (data(); as r) {
        @if (r.count === 0) {
          <div class="card empty">
            <p><strong>{{ 'Nothing to review.' | t }}</strong> {{ 'No machine changes or unusual sessions.' | t }}</p>
            <p class="small">{{ 'When you use a different machine, add its tag to the exercise note in Hevy, like' | t }} <span class="tag">#brand:matrix</span>.</p>
            <a class="btn" routerLink="/">{{ 'Back to exercises' | t }}</a>
          </div>
        }

        <div class="findings">
          @for (g of r.gymChanges; track g.key) {
            <section class="finding big">
              <p class="kind">{{ '{n} machines changed on the same days' | t: { n: g.steps.length } }}</p>
              <h2>{{ 'Did you change gyms around {date}?' | t: { date: fmtDate(g.date) } }}</h2>
              <p class="small muted">{{ 'These exercises jumped together and stayed there. That usually means different machines, not a sudden change in strength.' | t }}</p>
              <table class="changes">
                <thead><tr><th>{{ 'Exercise' | t }}</th><th class="num">{{ 'Before' | t }}</th><th class="num">{{ 'After' | t }}</th><th class="num">{{ 'Change' | t }}</th></tr></thead>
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
              <p class="small muted">{{ 'Estimated 1RM, typical level before and after.' | t }}</p>
              <div class="actions">
                <button class="btn primary" (click)="acceptSteps(g.steps, 'after', g.date)">{{ 'Yes, name the new machines' | t }}</button>
                <button class="btn" (click)="acceptSteps(g.steps, 'before', g.date)">{{ 'The old ones were different' | t }}</button>
                <button class="btn ghost" (click)="dismiss(g.key)">{{ 'No, dismiss' | t }}</button>
              </div>
            </section>
          }

          @for (s of r.steps; track s.key) {
            <section class="finding">
              <p class="kind">{{ (s.ratio < 1 ? 'Lasting drop' : 'Lasting jump') | t }} <span class="delta" [class.down]="s.ratio < 1">{{ pct(s.ratio) }}</span></p>
              <h2>{{ '{exercise} since {date}' | t: { exercise: s.exerciseTitle, date: fmtDate(s.firstAfter) } }}</h2>
              <p class="small muted">{{ 'Estimated 1RM went from about {before} to {after} and stayed there for {n} sessions. A different machine?' | t: { before: fmtKg(s.levelBefore), after: fmtKg(s.levelAfter), n: s.after.length } }}</p>
              <div class="actions">
                <button class="btn primary" (click)="acceptSteps([s], 'after', s.firstAfter)">{{ 'Yes, name the machine since then' | t }}</button>
                <button class="btn" (click)="acceptSteps([s], 'before', s.firstAfter)">{{ 'The earlier one was different' | t }}</button>
                <button class="btn ghost" (click)="dismiss(s.key)">{{ 'Real change, dismiss' | t }}</button>
              </div>
            </section>
          }

          @for (a of r.alternations; track a.key) {
            <section class="finding">
              <p class="kind">{{ 'Two levels, back and forth' | t }}</p>
              <h2>{{ '{exercise}: two machines?' | t: { exercise: a.exerciseTitle } }}</h2>
              <p class="small muted">
                {{ 'Your sessions alternate between about {low} ({lowN} sessions) and about {high} ({highN} sessions) estimated 1RM. That looks like two machines in the same gym.' | t: { low: fmtKg(a.lowLevel), lowN: a.low.length, high: fmtKg(a.highLevel), highN: a.high.length } }}
              </p>
              <div class="actions">
                <button class="btn primary" (click)="acceptAlternation(a, 'low')">{{ 'The lighter sessions are another machine' | t }}</button>
                <button class="btn" (click)="acceptAlternation(a, 'high')">{{ 'The heavier ones are' | t }}</button>
                <button class="btn ghost" (click)="dismiss(a.key)">{{ 'Dismiss' | t }}</button>
              </div>
            </section>
          }

          @for (t of r.unknownTags; track t.key) {
            <section class="finding">
              <p class="kind">{{ 'New tag in your notes' | t }}</p>
              <h2><span class="tag">#brand:{{ t.tag }}</span> {{ t.occurrences.length | tn: 'in {n} note of {exercise}' : 'in {n} notes of {exercise}' : { exercise: t.exerciseTitle } }}</h2>
              <p class="small muted">
                @if (t.closestTag) { {{ 'Did you mean' | t }} <span class="tag">#brand:{{ t.closestTag }}</span>? }
                @else if (t.sameTagProfileName) { {{ 'You already use this tag for "{name}" on another exercise.' | t: { name: t.sameTagProfileName } }} }
                @else { {{ 'This tag is not a machine profile yet. Last used {date}.' | t: { date: fmtDate(last(t.occurrences)) } }} }
              </p>
              <div class="actions">
                @if (t.closestTag) {
                  <button class="btn primary" (click)="alias(t)">{{ 'Treat {a} as {b}' | t: { a: '#brand:' + t.tag, b: '#brand:' + t.closestTag } }}</button>
                }
                <button class="btn" [class.primary]="!t.closestTag" (click)="createFromTag(t)">{{ 'Create a machine for {tag}' | t: { tag: '#brand:' + t.tag } }}</button>
                <button class="btn ghost" (click)="dismiss(t.key)">{{ 'Not a machine' | t }}</button>
              </div>
            </section>
          }

          @if (r.uncertain.length) {
            <section class="finding">
              <p class="kind">{{ r.uncertain.length | tn: '{n} session' : '{n} sessions' }}</p>
              <h2>{{ 'Unusual weights' | t }}</h2>
              <p class="small muted">{{ 'These sessions are far from normal for the machine they are on. Wrong machine, or just a different day?' | t }}</p>
              <div class="rack unc">
                @for (u of r.uncertain; track u.key) {
                  <div class="unc-row">
                    <div class="grow">
                      <a [routerLink]="['/exercise', u.templateId]">{{ u.exerciseTitle }}</a>, {{ fmtDate(u.date) }}
                      <div class="small muted">{{ 'Estimated 1RM {e1rm}. Usual on {machine}: about {expected}.' | t: { e1rm: fmtKg(u.e1Rm), machine: u.currentProfileName, expected: fmtKg(u.expected) } }}</div>
                    </div>
                    <div class="row">
                      @if (u.suggestedProfileName) {
                        <button class="btn small primary" (click)="moveUncertain(u)">{{ 'Move to {machine}' | t: { machine: u.suggestedProfileName } }}</button>
                      }
                      <button class="btn small ghost" (click)="dismiss(u.key)">{{ "It's correct" | t }}</button>
                    </div>
                  </div>
                }
              </div>
            </section>
          }
        </div>
      } @else if (!error()) {
        <p class="muted">{{ 'Looking for changes…' | t }}</p>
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
  async acceptSteps(steps: Step[], side: 'before' | 'after', date: string) {
    const created = await this.profileDialog.open({
      templateIds: [...new Set(steps.map(s => s.templateId))],
      heading: t(side === 'after' ? 'Which machine did you use from {date}?' : 'Which machine did you use before {date}?', { date: fmtDate(date) }),
      intro: steps.length > 1 ? t('For the {n} exercises above. You can rename one later.', { n: steps.length }) : undefined,
      confirmLabel: t('Move sessions'),
    });
    if (!created) return;
    await this.moveTo(created, steps.map(s => ({ templateId: s.templateId, refs: side === 'after' ? s.after : s.before })));
  }

  async acceptAlternation(a: Alternation, side: 'low' | 'high') {
    const created = await this.profileDialog.open({
      templateIds: [a.templateId],
      heading: t(side === 'low' ? 'Which machine are the lighter sessions?' : 'Which machine are the heavier sessions?'),
      confirmLabel: t('Move sessions'),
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

  async createFromTag(found: UnknownTag) {
    await this.profileDialog.open({
      templateIds: [found.templateId],
      heading: t('Add {tag} as a machine', { tag: tagText(found.tag) }),
      intro: t('It is already in your Hevy notes, so nothing is written.'),
      tag: found.tag,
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
