import { Component, computed, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, errorMessage } from '../core/api';
import { confidenceLabel } from '../core/format';
import { ConvertResult, ExerciseSummary } from '../core/models';
import { TPipe } from '../core/i18n';
import { Session } from '../core/session';
import { seriesColor } from '../shared/chart';
import { WeightStack } from '../shared/weight-stack';

const BASE = 'base';

@Component({
  selector: 'app-converter',
  imports: [FormsModule, WeightStack, TPipe],
  template: `
    <main class="container">
      <div class="page-head">
        <div>
          <h1>{{ 'What do I load here?' | t }}</h1>
          <p class="muted">{{ 'From your own sessions on both machines.' | t }}</p>
        </div>
      </div>
      @if (error()) { <div class="banner danger">{{ error() }}</div> }

      @if (exercises().length === 0 && loaded()) {
        <div class="card empty">
          <p>{{ "The converter needs an exercise with at least two machines. Add a machine from an exercise's page, or confirm a finding in Review." | t }}</p>
        </div>
      } @else if (exercise(); as e) {
        <div class="layout">
          <form class="controls card" (submit)="$event.preventDefault()">
            <label class="field">{{ 'Exercise' | t }}
              <select name="ex" [ngModel]="templateId()" (ngModelChange)="pick($event)">
                @for (x of exercises(); track x.templateId) { <option [value]="x.templateId">{{ x.title }}</option> }
              </select>
            </label>
            <label class="field">{{ 'I lift' | t }}
              <div class="row"><input name="w" type="number" min="0" step="0.5" [ngModel]="weight()" (ngModelChange)="weight.set(+$event)" class="weight" /> kg</div>
            </label>
            <label class="field">{{ 'on' | t }}
              <select name="from" [ngModel]="from()" (ngModelChange)="from.set($event)">
                @for (p of e.profiles; track p.id) { <option [value]="p.id ?? BASE">{{ p.name }}</option> }
              </select>
            </label>
            <label class="field">{{ "and I'm moving to" | t }}
              <select name="to" [ngModel]="to()" (ngModelChange)="to.set($event)">
                @for (p of e.profiles; track p.id) { <option [value]="p.id ?? BASE">{{ p.name }}</option> }
              </select>
            </label>
            <button type="button" class="btn small ghost swap" (click)="swap()">{{ 'Swap machines' | t }}</button>
          </form>

          <section class="result card" aria-live="polite">
            @if (result(); as r) {
              @if (r.weight != null) {
                <div class="stacks">
                  <app-weight-stack [pinKg]="weight()" [maxKg]="scale()" [label]="nameOf(from())" [color]="colorOf(from())" />
                  <app-weight-stack [pinKg]="r.weight" [maxKg]="scale()" [label]="nameOf(to())" [color]="colorOf(to())"
                                    [display]="'~' + r.weight" />
                </div>
                <p class="verdict">
                  {{ 'Start with about' | t }} <strong>{{ r.weight }} kg</strong> {{ 'on {machine}.' | t: { machine: nameOf(to()) } }}
                  {{ 'The estimate is {kg} kg, with' | t: { kg: r.exact } }} <span class="chip" [class.ok]="r.confidence === 'solid'" [class.warn]="r.confidence === 'rough'">{{ conf[r.confidence ?? 'none'] }}</span>{{ ' confidence.' | t }}
                </p>
                <p class="small muted">{{ 'Cam and lever machines change resistance through the movement, so adjust after your first set.' | t }}</p>
              } @else {
                <p class="muted">{{ r.reason | t }}</p>
              }
            }
          </section>
        </div>
      } @else if (!error()) {
        <p class="muted">{{ 'Loading…' | t }}</p>
      }
    </main>
  `,
  styles: `
    .layout { display: grid; grid-template-columns: 280px minmax(0, 1fr); gap: 20px; align-items: start; }
    .controls { display: flex; flex-direction: column; gap: 14px; }
    .weight { width: 110px; font-variation-settings: "wdth" 75; font-weight: 700; font-size: 20px; }
    .swap { align-self: flex-start; padding-left: 0; }
    .stacks { display: flex; justify-content: center; gap: 32px; flex-wrap: wrap; margin-bottom: 16px; }
    .verdict { font-size: 17px; }
    @media (max-width: 760px) {
      .layout { grid-template-columns: 1fr; gap: 12px; }
      .controls { display: grid; grid-template-columns: 1fr 1fr; gap: 10px 12px; padding: 14px; }
      .controls .field:first-child { grid-column: 1 / -1; }
      .weight { width: 80px; }
      .swap { grid-column: 1 / -1; }
      .stacks { gap: 8px; }
    }
  `,
})
export class ConverterPage {
  private api = inject(Api);
  private session = inject(Session);
  readonly BASE = BASE;
  readonly conf = confidenceLabel;

  readonly all = signal<ExerciseSummary[]>([]);
  readonly loaded = signal(false);
  readonly error = signal<string | null>(null);
  readonly templateId = signal<string>('');
  readonly from = signal<string>(BASE);
  readonly to = signal<string>(BASE);
  readonly weight = signal(40);
  readonly result = signal<ConvertResult | null>(null);

  readonly exercises = computed(() => this.all().filter(e => e.profiles.length > 1));
  readonly exercise = computed(() => this.exercises().find(e => e.templateId === this.templateId()) ?? null);
  readonly scale = computed(() => Math.max(this.weight(), this.result()?.weight ?? 0) * 1.3);

  constructor() {
    effect(() => {
      this.session.version();
      this.api.overview().then(o => {
        this.all.set(o.exercises);
        this.loaded.set(true);
        if (!this.exercise() && this.exercises().length) this.pick(this.exercises()[0].templateId);
      }).catch(e => this.error.set(errorMessage(e)));
    });

    effect(() => {
      const e = this.exercise();
      const from = this.from();
      const to = this.to();
      const w = this.weight();
      if (!e || !(w > 0)) { this.result.set(null); return; }
      this.api.convert(e.templateId, from === BASE ? null : from, to === BASE ? null : to, w)
        .then(r => this.result.set(r))
        .catch(err => this.error.set(errorMessage(err)));
    });
  }

  private index(key: string) {
    return this.exercise()?.profiles.findIndex(p => (p.id ?? BASE) === key) ?? 0;
  }
  nameOf(key: string) { return this.exercise()?.profiles[this.index(key)]?.name ?? ''; }
  colorOf(key: string) { return seriesColor(Math.max(0, this.index(key))); }

  swap() {
    const f = this.from();
    this.from.set(this.to());
    this.to.set(f);
    const r = this.result();
    if (r?.weight) this.weight.set(r.weight);
  }

  pick(templateId: string) {
    this.templateId.set(templateId);
    const e = this.exercises().find(x => x.templateId === templateId);
    this.from.set(BASE);
    this.to.set(e?.profiles.find(p => p.id)?.id ?? BASE);
    const base = e?.profiles[0];
    if (base?.lastWeight) this.weight.set(base.lastWeight);
  }
}
