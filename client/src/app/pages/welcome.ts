import { Component, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Api, errorMessage } from '../core/api';
import { TPipe, t } from '../core/i18n';
import { LangSelect } from '../shared/lang-select';
import { Session } from '../core/session';
import { WeightStack } from '../shared/weight-stack';

const ERRORS: Record<string, string> = {
  access_denied: 'You declined the connection in Hevy, so nothing was shared.',
  not_configured: 'Sign in with Hevy is not set up on this server yet. The sample data works without it.',
  invalid_state: 'The sign-in link expired. Sign in again.',
  invalid_request: 'Hevy did not finish the sign-in. Sign in again.',
  token_exchange: 'Hevy did not accept the sign-in. Sign in again.',
};

@Component({
  selector: 'app-welcome',
  imports: [WeightStack, TPipe, LangSelect, RouterLink],
  template: `
    @if (!signedIn()) {
    <header class="bar"><app-lang-select /><span class="wordmark">Calibra</span><span class="for">{{ 'for Hevy' | t }}</span></header>
    }

    <main class="container">
      <section class="hero">
        <div class="copy">
          <h1>{{ 'Same lift.' | t }}<br />{{ 'Different machine.' | t }}</h1>
          <p class="lead">
            {{ "Your gym's cable and the one across town load differently, but Hevy files them as one exercise." | t }}
            {{ 'Calibra gives each exercise a profile per machine, so a new gym stops looking like a lost month and a lighter stack stops handing out fake PRs.' | t }}
          </p>

          @if (signedIn()) {
            <div class="row actions">
              <a class="btn primary big" routerLink="/">{{ 'Go to my exercises' | t }}</a>
            </div>
          } @else {
          @if (error()) { <div class="banner warn">{{ error() }}</div> }

          <div class="row actions">
            @if (configured()) {
              <a class="btn primary big" href="/auth/login">{{ 'Sign in with Hevy' | t }}</a>
            }
            <button class="btn big" [class.primary]="!configured()" (click)="demo()" [disabled]="starting()">
              {{ (starting() ? 'Loading sample workouts…' : 'Try it with sample workouts') | t }}
            </button>
          </div>
          <p class="small muted">{{ 'Calibra reads your workouts. It only writes to Hevy when you confirm, and only a short tag in an exercise note, which you can undo.' | t }}</p>
          }
        </div>

        <div class="stacks" [attr.aria-label]="'Example: 40 kg on one cable is about 25 kg on another' | t">
          <app-weight-stack [pinKg]="40" [maxKg]="60" [label]="'Old gym cable' | t" color="var(--series-0)" />
          <div class="equals" aria-hidden="true">
            <span class="same">{{ 'same effort' | t }}</span>
            <svg width="44" height="12" viewBox="0 0 44 12"><path d="M0 3h44M0 9h44" stroke="currentColor" stroke-width="2"/></svg>
            <span class="factor">×0.62</span>
          </div>
          <app-weight-stack [pinKg]="25" [maxKg]="60" [label]="'New gym, Matrix' | t" color="var(--series-1)" />
        </div>
      </section>

      <section class="steps" [attr.aria-label]="'How it works' | t">
        <ol>
          <li>
            <h3>{{ 'It spots the jumps' | t }}</h3>
            <p>{{ 'Calibra reads your history and finds sudden drops or jumps that last, like five machines going down the same week.' | t }}</p>
          </li>
          <li>
            <h3>{{ 'You name the machine' | t }}</h3>
            <p>{{ 'Confirm once: "Matrix", "Hammer Select", "the cable by the window". Calibra moves those sessions and adds' | t }} <strong>#brand:matrix</strong> {{ 'to the Hevy note.' | t }}</p>
          </li>
          <li>
            <h3>{{ 'Progress reads true' | t }}</h3>
            <p>{{ 'Each machine keeps its own records. A conversion factor joins them into one line and tells you what to load next time.' | t }}</p>
          </li>
        </ol>
      </section>

      <p class="small muted foot">{{ 'Independent project, not affiliated with Hevy.' | t }}</p>
    </main>
  `,
  styles: `
    .bar { background: var(--frame); color: #e4e9ec; padding: 14px 20px; display: flex; align-items: baseline; gap: 10px; border-bottom: 3px solid var(--frame-2); }
    .wordmark { font-variation-settings: "wdth" 62; font-weight: 850; font-size: 26px; color: #fff; }
    .wordmark::after { content: ""; display: inline-block; width: 8px; height: 8px; border-radius: 50%; background: var(--pin); margin-left: 3px; vertical-align: 2px; }
    .for { color: #aab7c0; font-size: 14px; }

    .hero { display: grid; grid-template-columns: minmax(0, 1.15fr) minmax(0, 1fr); gap: 48px; align-items: center; padding: 32px 0 48px; }
    h1 { font-variation-settings: "wdth" 62; font-weight: 850; font-size: clamp(48px, 7.5vw, 84px); line-height: 0.92; letter-spacing: -0.01em; margin-bottom: 20px; }
    .lead { font-size: 18px; line-height: 1.5; max-width: 34em; }
    .actions { margin: 24px 0 12px; }

    .stacks { display: flex; align-items: flex-end; justify-content: center; gap: 12px; padding: 24px 16px; background: var(--plate); border: 1px solid var(--line); border-radius: var(--r); }
    .equals { display: flex; flex-direction: column; align-items: center; gap: 6px; color: var(--steel); padding-bottom: 120px; }
    .same { font-size: 13px; }
    .factor { font-variation-settings: "wdth" 70; font-weight: 750; font-size: 18px; color: var(--ink); }

    .steps ol { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(3, 1fr); gap: 0; counter-reset: step; border-top: 3px solid var(--frame); }
    .steps li { counter-increment: step; padding: 20px 24px 8px 0; }
    .steps li + li { padding-left: 24px; border-left: 1px solid var(--line); }
    .steps li::before {
      content: counter(step); display: block; margin-bottom: 8px;
      font-variation-settings: "wdth" 62; font-weight: 850; font-size: 40px; line-height: 1; color: var(--pin);
      -webkit-text-stroke: 1px #b98b00;
    }
    .steps p { color: var(--steel); }
    .foot { margin-top: 32px; }

    @media (max-width: 820px) {
      .hero { grid-template-columns: 1fr; gap: 28px; padding-top: 16px; }
      .steps ol { grid-template-columns: 1fr; }
      .steps li, .steps li + li { padding: 16px 0 4px; border-left: none; }
      .steps li + li { border-top: 1px solid var(--line); }
    }
    @media (max-width: 420px) {
      .stacks { gap: 4px; padding: 16px 4px; }
      .equals { padding-bottom: 100px; }
    }
  `,
})
export class WelcomePage {
  readonly session = inject(Session);
  private api = inject(Api);
  private router = inject(Router);
  readonly starting = signal(false);
  readonly error = signal<string | null>(null);
  readonly signedIn = this.session.authenticated;
  readonly configured = () => this.session.me()?.hevyConfigured !== false;

  constructor() {
    const code = inject(ActivatedRoute).snapshot.queryParamMap.get('error');
    if (code) this.error.set(t(ERRORS[code] ?? 'Sign-in did not finish. Sign in again.'));
  }

  async demo() {
    this.starting.set(true);
    try {
      await this.api.startDemo();
      await this.session.load();
      this.session.changed();
      await this.router.navigateByUrl('/review');
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.starting.set(false);
    }
  }
}
