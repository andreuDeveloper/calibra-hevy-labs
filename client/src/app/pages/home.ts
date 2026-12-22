import { Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, errorMessage } from '../core/api';
import { confidenceLabel, fmtDate, fmtFactor, fmtKg } from '../core/format';
import { Overview } from '../core/models';
import { TPipe, TnPipe } from '../core/i18n';
import { Session } from '../core/session';
import { seriesColor } from '../shared/chart';

@Component({
  selector: 'app-home',
  imports: [RouterLink, TPipe, TnPipe],
  template: `
    <main class="container">
      @if (error()) { <div class="banner danger">{{ error() }}</div> }

      @if (data(); as d) {
        <div class="page-head">
          <div>
            <h1>{{ 'Machine exercises' | t }}</h1>
            @if (d.firstDate) {
              <p class="muted">{{ d.workoutCount | tn: '{n} workout from {from} to {to}' : '{n} workouts from {from} to {to}' : { from: fmtDate(d.firstDate), to: fmtDate(d.lastDate) } }}</p>
            }
          </div>
          @if (d.reviewCount > 0) {
            <a class="btn primary" routerLink="/review">{{ d.reviewCount | tn: 'Review {n} finding' : 'Review {n} findings' }}</a>
          }
        </div>

        @if (d.workoutCount === 0) {
          <div class="card empty">
            @if (session.me()?.syncing) {
              <div class="importing" role="status">
                <div class="lift" aria-hidden="true">
                  @for (p of plates; track p) { <span [style.animation-delay]="p * 120 + 'ms'"></span> }
                </div>
                <div>
                  <p>{{ 'Importing your workouts from Hevy. This takes a few seconds per hundred workouts.' | t }}</p>
                  <p class="small muted count">
                    @if (session.me()?.importedWorkouts) {
                      {{ session.me()?.importedWorkouts | tn: '{n} workout imported so far' : '{n} workouts imported so far' }}
                    } @else {
                      {{ 'Connecting to Hevy…' | t }}
                    }
                  </p>
                </div>
              </div>
            } @else {
              <p>{{ 'No workouts yet. Log one in Hevy, then sync.' | t }}</p>
              <button class="btn primary" (click)="session.sync()">{{ 'Sync with Hevy' | t }}</button>
            }
          </div>
        }

        @if (machines().length) {
          <div class="rack">
            @for (e of machines(); track e.templateId) {
              <a class="ex" [routerLink]="['/exercise', e.templateId]">
                <div class="title">
                  <h3>{{ e.title }}</h3>
                  <div class="marks">
                    @if (e.reviewItems) { <span class="chip warn">{{ '{n} to review' | t: { n: e.reviewItems } }}</span> }
                    @if (e.pendingWrites) { <span class="chip accent">{{ e.pendingWrites | tn: '{n} tag to write' : '{n} tags to write' }}</span> }
                    @if (e.profiles.length === 1 && !e.reviewItems) { <span class="small muted">{{ 'One machine so far' | t }}</span> }
                  </div>
                </div>
                <div class="plates">
                  @for (p of e.profiles; track p.id; let i = $index) {
                    @if (p.sessionCount > 0 || p.id) {
                      <div class="plate-tag" [style.--c]="color(i)">
                        <span class="name">{{ p.name }}@if (p.tag) {<span class="tag">#brand:{{ p.tag }}</span>}</span>
                        <span class="meta">
                          {{ p.sessionCount | tn: 'best {kg}, {n} session' : 'best {kg}, {n} sessions' : { kg: fmtKg(p.bestWeight) } }}
                          @if (p.id && p.factor) { <br />{{ '{factor} vs base, {confidence}' | t: { factor: fmtFactor(p.factor), confidence: conf[p.confidence] } }} }
                        </span>
                      </div>
                    }
                  }
                </div>
              </a>
            }
          </div>
        } @else if (d.workoutCount > 0) {
          <div class="card empty"><p>{{ 'No machine exercises in your history yet. Calibra only looks at exercises whose equipment in Hevy is "Machine".' | t }}</p></div>
        }
      } @else if (!error()) {
        <p class="muted">{{ 'Loading your exercises…' | t }}</p>
      }
    </main>
  `,
  styles: `
    /* A small weight stack: plates light up from the top one by one, like the pin going down. */
    .importing { display: flex; align-items: center; gap: 20px; }
    .importing .count { margin-top: 4px; font-variant-numeric: tabular-nums; }
    .lift { display: flex; flex-direction: column; gap: 3px; flex: none; padding: 0 6px; border-left: 2px solid var(--line-strong); border-right: 2px solid var(--line-strong); }
    .lift span { display: block; width: 38px; height: 6px; border-radius: 1.5px; background: var(--plate-2); border: 1px solid var(--line-strong); animation: plate 1.6s ease-in-out infinite; }
    @keyframes plate {
      0%, 15% { background: var(--plate-2); border-color: var(--line-strong); }
      35%, 65% { background: var(--pin); border-color: #b98b00; }
      85%, 100% { background: var(--plate-2); border-color: var(--line-strong); }
    }
    @media (prefers-reduced-motion: reduce) {
      .lift span { animation: none; }
      .lift span:nth-child(-n + 3) { background: var(--pin); border-color: #b98b00; }
    }
    .ex { display: grid; grid-template-columns: minmax(200px, 1fr) auto; gap: 12px 24px; align-items: center; padding: 16px 20px; color: inherit; text-decoration: none; }
    .ex:hover { background: var(--plate-2); }
    .ex:hover h3 { text-decoration: underline; text-decoration-thickness: 2px; text-underline-offset: 3px; }
    .title h3 { margin: 0 0 4px; font-size: 20px; }
    .marks { display: flex; gap: 6px; flex-wrap: wrap; align-items: center; }
    .plates { display: flex; gap: 8px; flex-wrap: wrap; justify-content: flex-end; }
    @media (max-width: 700px) {
      .ex { grid-template-columns: 1fr; padding: 14px 16px; }
      .plates { justify-content: flex-start; }
    }
  `,
})
export class HomePage {
  readonly session = inject(Session);
  private api = inject(Api);
  readonly data = signal<Overview | null>(null);
  readonly plates = [0, 1, 2, 3, 4, 5];
  readonly error = signal<string | null>(null);
  readonly machines = computed(() => this.data()?.exercises ?? []);

  readonly conf = confidenceLabel;
  fmtDate = fmtDate;
  fmtKg = fmtKg;
  fmtFactor = fmtFactor;
  color = seriesColor;

  constructor() {
    effect(() => {
      this.session.version();
      this.api.overview().then(d => this.data.set(d)).catch(e => this.error.set(errorMessage(e)));
    });
  }
}
