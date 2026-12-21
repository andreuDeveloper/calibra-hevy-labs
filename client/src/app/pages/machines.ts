import { Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, errorMessage } from '../core/api';
import { confidenceLabel, fmtFactor } from '../core/format';
import { Profile } from '../core/models';
import { TPipe, TnPipe } from '../core/i18n';
import { Session } from '../core/session';

/** All machine profiles, grouped by their #brand: tag. */
@Component({
  selector: 'app-machines',
  imports: [RouterLink, TPipe, TnPipe],
  template: `
    <main class="container">
      <div class="page-head">
        <div>
          <h1>{{ 'Machines' | t }}</h1>
          <p class="muted">{{ 'Your machines and the exercises you did on them. Each exercise keeps its own conversion factor, because the same machine loads differently for each movement.' | t }}</p>
        </div>
      </div>
      @if (error()) { <div class="banner danger">{{ error() }}</div> }

      @for (g of groups(); track g.tag) {
        <section class="brand">
          <h2>{{ g.name }} <span class="n">#brand:{{ g.tag }}</span></h2>
          <div class="rack">
            @for (p of g.profiles; track p.id) {
              <a class="m" [routerLink]="['/exercise', p.templateId]">
                <span class="who">
                  <strong>{{ p.exerciseTitle }}</strong>@if (p.name !== g.name) { <span class="muted">{{ p.name }}</span> }
                </span>
                <span class="num sessions">{{ p.sessionCount }} <span class="muted small">{{ p.sessionCount | tn: 'session' : 'sessions' }}</span></span>
                <span class="num factor">{{ fmtFactor(p.factor) }} <span class="chip" [class.ok]="p.confidence === 'solid'" [class.warn]="p.confidence === 'rough'">{{ conf[p.confidence ?? 'none'] }}</span></span>
              </a>
            }
          </div>
        </section>
      } @empty {
        @if (loaded()) {
          <div class="card empty">
            <p>{{ 'No machine profiles yet.' | t }}</p>
            <p class="small">{{ 'Open an exercise and add a machine, or confirm a suggestion in Review.' | t }}</p>
            <a class="btn" routerLink="/review">{{ 'Go to Review' | t }}</a>
          </div>
        }
      }

    </main>
  `,
  styles: `
    .brand + .brand { margin-top: 28px; }
    .brand h2 { margin-bottom: 8px; }
    .n { font-size: 15px; color: var(--steel); font-weight: 600; font-variation-settings: normal; }
    .m { display: grid; grid-template-columns: minmax(200px, 1fr) 110px 150px; gap: 8px 16px; align-items: center; padding: 12px 18px; color: inherit; text-decoration: none; }
    .m:hover { background: var(--plate-2); }
    .m:hover strong { text-decoration: underline; }
    .who { display: flex; flex-wrap: wrap; gap: 4px 8px; align-items: baseline; }
    .factor { font-variation-settings: var(--narrow); font-weight: 700; font-size: 17px; }
    .factor .chip { font-variation-settings: normal; font-size: 12px; }
    @media (max-width: 700px) {
      .m { grid-template-columns: 1fr auto; padding: 12px 14px; }
      .who { grid-column: 1 / -1; }
      .sessions { text-align: left; }
    }
  `,
})
export class MachinesPage {
  private api = inject(Api);
  private session = inject(Session);
  readonly profiles = signal<Profile[]>([]);
  readonly loaded = signal(false);
  readonly error = signal<string | null>(null);
  readonly conf = confidenceLabel;
  fmtFactor = fmtFactor;

  /** One group per tag: the same #brand: tag on several exercises is the same machine or brand. */
  readonly groups = computed(() => {
    const map = new Map<string, Profile[]>();
    for (const p of this.profiles()) map.set(p.tag, [...(map.get(p.tag) ?? []), p]);
    return [...map.entries()]
      .map(([tag, profiles]) => ({ tag, name: profiles[0].name, profiles }))
      .sort((a, b) => a.name.localeCompare(b.name));
  });

  constructor() {
    effect(() => {
      this.session.version();
      this.api.profiles().then(r => {
        this.profiles.set(r.profiles);
        this.loaded.set(true);
      }).catch(e => this.error.set(errorMessage(e)));
    });
  }
}
