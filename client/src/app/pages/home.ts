import { Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, errorMessage } from '../core/api';
import { confidenceLabel, fmtDate, fmtFactor, fmtKg } from '../core/format';
import { Overview } from '../core/models';
import { Session } from '../core/session';
import { seriesColor } from '../shared/chart';

@Component({
  selector: 'app-home',
  imports: [RouterLink],
  template: `
    <main class="container">
      @if (error()) { <div class="banner danger">{{ error() }}</div> }

      @if (data(); as d) {
        <div class="page-head">
          <div>
            <h1>Machine exercises</h1>
            @if (d.firstDate) {
              <p class="muted">{{ d.workoutCount }} workouts from {{ fmtDate(d.firstDate) }} to {{ fmtDate(d.lastDate) }}</p>
            }
          </div>
          @if (d.reviewCount > 0) {
            <a class="btn primary" routerLink="/review">Review {{ d.reviewCount }} finding{{ d.reviewCount === 1 ? '' : 's' }}</a>
          }
        </div>

        @if (d.workoutCount === 0) {
          <div class="card empty">
            @if (session.me()?.syncing) {
              <p>Importing your workouts from Hevy. This takes a few seconds per hundred workouts.</p>
            } @else {
              <p>No workouts yet. Log one in Hevy, then sync.</p>
              <button class="btn primary" (click)="session.sync()">Sync with Hevy</button>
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
                    @if (e.reviewItems) { <span class="chip warn">{{ e.reviewItems }} to review</span> }
                    @if (e.pendingWrites) { <span class="chip accent">{{ e.pendingWrites }} tags to write</span> }
                    @if (e.profiles.length === 1 && !e.reviewItems) { <span class="small muted">One machine so far</span> }
                  </div>
                </div>
                <div class="plates">
                  @for (p of e.profiles; track p.id; let i = $index) {
                    @if (p.sessionCount > 0 || p.id) {
                      <div class="plate-tag" [style.--c]="color(i)">
                        <span class="name">{{ p.name }}@if (p.tag) {<span class="tag">#{{ p.tag }}</span>}</span>
                        <span class="meta">
                          best {{ fmtKg(p.bestWeight) }}, {{ p.sessionCount }} sessions
                          @if (p.id && p.factor) { <br />{{ fmtFactor(p.factor) }} vs base, {{ conf[p.confidence] }} }
                        </span>
                      </div>
                    }
                  }
                </div>
              </a>
            }
          </div>
        } @else if (d.workoutCount > 0) {
          <div class="card empty"><p>No machine or cable exercises in your history. Free-weight exercises are listed below.</p></div>
        }

        @if (others().length) {
          <details class="others">
            <summary>Free weights and other exercises ({{ others().length }})</summary>
            <p class="small muted">A different machine matters less here, but you can still add profiles, for example for two barbells that weigh differently.</p>
            <div class="rack">
              @for (e of others(); track e.templateId) {
                <a class="other" [routerLink]="['/exercise', e.templateId]">
                  <span>{{ e.title }}</span>
                  <span class="muted small">{{ e.sessionCount }} sessions</span>
                </a>
              }
            </div>
          </details>
        }
      } @else if (!error()) {
        <p class="muted">Loading your exercises…</p>
      }
    </main>
  `,
  styles: `
    .ex { display: grid; grid-template-columns: minmax(200px, 1fr) auto; gap: 12px 24px; align-items: center; padding: 16px 20px; color: inherit; text-decoration: none; }
    .ex:hover { background: var(--plate-2); }
    .ex:hover h3 { text-decoration: underline; text-decoration-thickness: 2px; text-underline-offset: 3px; }
    .title h3 { margin: 0 0 4px; font-size: 20px; }
    .marks { display: flex; gap: 6px; flex-wrap: wrap; align-items: center; }
    .plates { display: flex; gap: 8px; flex-wrap: wrap; justify-content: flex-end; }
    .others { margin-top: 32px; }
    .others summary { cursor: pointer; font-weight: 650; padding: 8px 0; }
    .other { display: flex; justify-content: space-between; gap: 12px; padding: 10px 20px; color: inherit; text-decoration: none; }
    .other:hover { background: var(--plate-2); }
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
  readonly error = signal<string | null>(null);
  readonly machines = computed(() => this.data()?.exercises.filter(e => e.isMachine || e.profiles.length > 1) ?? []);
  readonly others = computed(() => this.data()?.exercises.filter(e => !e.isMachine && e.profiles.length <= 1) ?? []);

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
