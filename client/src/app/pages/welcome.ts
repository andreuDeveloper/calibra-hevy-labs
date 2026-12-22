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
    <header class="bar"><div class="bar-in"><app-lang-select /><span class="wordmark">Calibra</span><span class="for">{{ 'for Hevy' | t }}</span></div></header>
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

      <section class="problem" aria-labelledby="problem-h">
        <div>
          <h2 id="problem-h">{{ 'One exercise, many machines' | t }}</h2>
          <p>{{ 'Change gyms, or just move to the cable on the other side of the room, and the weights stop meaning the same thing. Two brands can be 20 kg apart for the same effort.' | t }}</p>
          <p>{{ 'Hevy keeps it all in one history, so the chart drops, the suggested weight is wrong and your records come from the easier machine.' | t }}</p>
        </div>
        <figure class="ledger">
          <div class="line">
            <span class="what">{{ 'What Hevy shows' | t }}</span>
            <span class="kg">67.5 kg <span aria-hidden="true">→</span> 42.5 kg <span class="drop">−37 %</span></span>
          </div>
          <div class="line">
            <span class="what">{{ 'What happened' | t }}</span>
            <span class="kg">{{ 'Same effort, different cable' | t }}</span>
          </div>
          <figcaption class="small muted">{{ 'Triceps pushdown, the week after changing gyms.' | t }}</figcaption>
        </figure>
      </section>

      <section class="idea" aria-labelledby="idea-h">
        <h2 id="idea-h">{{ 'The original idea' | t }}</h2>
        <ol class="board">
          @for (s of board; track s.img; let i = $index) {
            <li>
              <img [src]="s.img" [alt]="s.text | t" width="960" height="2142" loading="lazy" />
              <p><span class="n">{{ i + 1 }}</span>{{ s.text | t }}</p>
            </li>
          }
        </ol>
        <p class="small muted">{{ 'Mockup drawn over Hevy screenshots. It is a proposal, not a Hevy feature.' | t }}</p>
        <div class="idea-foot">
          <p class="bridge">{{ "Hevy's API can't add that field, but it can write the exercise note. So Calibra keeps the machine in the note, as" | t }} <strong>#brand:matrix</strong>{{ ', and does the rest outside Hevy.' | t }}</p>
          <figure class="note">
            <div class="note-card">
              <p class="note-ex">{{ 'Triceps Pushdown (Cable)' | t }}</p>
              <p class="note-text">{{ 'Seat on 4, rope handle.' | t }} <mark>#brand:matrix</mark></p>
            </div>
            <figcaption class="small muted">{{ 'The exercise note in Hevy, after Calibra adds the tag.' | t }}</figcaption>
          </figure>
        </div>
      </section>

      <section class="steps" aria-labelledby="steps-h">
        <h2 id="steps-h">{{ 'How Calibra does it' | t }}</h2>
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
    .bar { background: var(--frame); color: #e4e9ec; border-bottom: 3px solid var(--frame-2); }
    .bar-in { max-width: 1040px; margin: 0 auto; padding: 12px 20px; display: flex; align-items: center; gap: 10px; }
    .wordmark { font-variation-settings: "wdth" 62; font-weight: 850; font-size: 26px; line-height: 1; color: #fff; }
    .wordmark::after { content: ""; display: inline-block; width: 8px; height: 8px; border-radius: 50%; background: var(--pin); margin-left: 3px; vertical-align: 2px; }
    .for { color: #aab7c0; font-size: 14px; line-height: 1; padding-top: 3px; }

    .hero { display: grid; grid-template-columns: minmax(0, 1.15fr) minmax(0, 1fr); gap: 48px; align-items: center; padding: 32px 0 48px; }
    h1 { font-variation-settings: "wdth" 62; font-weight: 850; font-size: clamp(48px, 7.5vw, 84px); line-height: 0.92; letter-spacing: -0.01em; margin-bottom: 20px; }
    .lead { font-size: 18px; line-height: 1.5; max-width: 34em; }
    .actions { margin: 24px 0 12px; }

    .stacks { display: flex; align-items: flex-end; justify-content: center; gap: 20px; padding: 24px 16px; background: var(--plate); border: 1px solid var(--line); border-radius: var(--r); }
    .equals { display: flex; flex-direction: column; align-items: center; gap: 6px; color: var(--steel); padding-bottom: 120px; }
    .same { font-size: 13px; max-width: 64px; text-align: center; line-height: 1.25; }
    .factor { font-variation-settings: "wdth" 70; font-weight: 750; font-size: 18px; color: var(--ink); }

    h2 { font-variation-settings: "wdth" 62; font-weight: 850; font-size: clamp(30px, 4vw, 40px); line-height: 1; margin-bottom: 14px; }
    section.problem, section.idea, section.steps { padding: 40px 0 8px; border-top: 1px solid var(--line); }
    section.problem p { max-width: 38em; }
    .idea-foot { display: grid; grid-template-columns: minmax(0, 1.6fr) minmax(0, 1fr); gap: 48px; align-items: center; margin-top: 28px; }
    .note { margin: 0; }
    .note-card { background: var(--plate); border: 1px solid var(--line); border-left: 3px solid var(--pin); border-radius: var(--r); padding: 14px 16px; }
    .note-ex { font-weight: 700; font-size: 14px; margin-bottom: 6px; }
    .note-text { font-size: 15px; color: var(--steel); }
    .note mark { background: none; color: var(--ink); font-weight: 700; box-shadow: inset 0 -3px var(--pin); }
    .note figcaption { margin-top: 8px; }
    section.problem p + p { margin-top: 10px; color: var(--steel); }

    .problem { display: grid; grid-template-columns: minmax(0, 1.15fr) minmax(0, 1fr); gap: 48px; align-items: center; }
    .ledger { margin: 0; background: var(--plate); border: 1px solid var(--line); border-radius: var(--r); padding: 6px 20px 14px; }
    .ledger .line { display: flex; flex-direction: column; gap: 2px; padding: 12px 0; border-bottom: 1px solid var(--line); }
    .ledger .what { font-size: 13px; color: var(--steel); }
    .ledger .kg { font-variation-settings: "wdth" 70; font-weight: 750; font-size: 22px; }
    .ledger .drop { color: var(--signal); margin-left: 6px; }
    .ledger figcaption { margin-top: 10px; }

    .board { list-style: none; margin: 24px 0 12px; padding: 0; display: grid; grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 16px; }
    .board img { display: block; width: 100%; height: auto; border-radius: 14px; border: 1px solid var(--line); }
    .board p { margin-top: 10px; font-size: 14px; line-height: 1.4; }
    .board .n { font-weight: 750; color: var(--steel); margin-right: 6px; font-variant-numeric: tabular-nums; }
    .idea .bridge { font-size: 18px; line-height: 1.5; }

    .steps h2 { margin-bottom: 20px; }
    .steps ol { list-style: none; margin: 0; padding: 0; display: grid; grid-template-columns: repeat(3, 1fr); gap: 0; counter-reset: step; }
    .steps li { counter-increment: step; padding: 4px 24px 8px 0; }
    .steps li + li { padding-left: 24px; border-left: 1px solid var(--line); }
    .steps li::before {
      content: counter(step); display: block; margin-bottom: 8px;
      font-variation-settings: "wdth" 62; font-weight: 850; font-size: 40px; line-height: 1; color: var(--pin);
      -webkit-text-stroke: 1px #b98b00;
    }
    .steps p { color: var(--steel); }
    .foot { margin-top: 32px; }

    @media (max-width: 820px) {
      .hero, .problem { grid-template-columns: 1fr; gap: 28px; padding-top: 16px; }
      .idea-foot { grid-template-columns: 1fr; gap: 16px; }
      .board { display: flex; overflow-x: auto; scroll-snap-type: x mandatory; padding-bottom: 8px; }
      .board li { flex: 0 0 46%; scroll-snap-align: start; }
      .steps ol { grid-template-columns: 1fr; }
      .steps li, .steps li + li { padding: 16px 0 4px; border-left: none; }
      .steps li + li { border-top: 1px solid var(--line); }
    }
    @media (max-width: 760px) {
      .bar-in { padding: 10px 16px; }
    }
    @media (max-width: 420px) {
      .actions { flex-direction: column; align-items: stretch; }
      .stacks { gap: 6px; padding: 16px 10px; }
      .equals { padding-bottom: 100px; }
    }
  `,
})
export class WelcomePage {
  readonly session = inject(Session);
  private api = inject(Api);
  private router = inject(Router);
  readonly board = [
    { img: 'storyboard/step-1.png', text: 'A Machine button next to Rest and Note. Nothing is picked by default.' },
    { img: 'storyboard/step-2.png', text: 'Pick one of your machines, or add a new one with its brand.' },
    { img: 'storyboard/step-3.png', text: '"Previous" shows the last session on that machine, so the suggested weight fits.' },
    { img: 'storyboard/step-4.png', text: '"All" shows the whole history, as today.' },
    { img: 'storyboard/step-5.png', text: 'Or the chart and records of one machine only.' },
  ];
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
