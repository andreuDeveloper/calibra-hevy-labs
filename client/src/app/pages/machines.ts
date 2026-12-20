import { Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api, errorMessage } from '../core/api';
import { confidenceLabel, fmtFactor } from '../core/format';
import { Profile } from '../core/models';
import { Session } from '../core/session';

/** All machine profiles, grouped by brand. */
@Component({
  selector: 'app-machines',
  imports: [RouterLink],
  template: `
    <main class="container">
      <div class="page-head">
        <div>
          <h1>Machines</h1>
          <p class="muted">Every machine profile, grouped by brand. A profile belongs to one exercise, because the same machine loads differently for each movement.</p>
        </div>
      </div>
      @if (error()) { <div class="banner danger">{{ error() }}</div> }

      @for (g of groups(); track g.brand) {
        <section class="brand">
          <h2>{{ g.brand }} <span class="n">{{ g.profiles.length }}</span></h2>
          <div class="rack">
            @for (p of g.profiles; track p.id) {
              <a class="m" [routerLink]="['/exercise', p.templateId]">
                <span class="who">
                  <strong>{{ p.name }}</strong>@if (p.model) { <span class="muted">{{ p.model }}</span> }
                  <span class="tag small">#{{ p.tag }}</span>
                </span>
                <span class="ex">{{ p.exerciseTitle }}</span>
                <span class="num sessions">{{ p.sessionCount }} <span class="muted small">sessions</span></span>
                <span class="num factor">{{ fmtFactor(p.factor) }} <span class="chip" [class.ok]="p.confidence === 'solid'" [class.warn]="p.confidence === 'rough'">{{ conf[p.confidence ?? 'none'] }}</span></span>
              </a>
            }
          </div>
        </section>
      } @empty {
        @if (loaded()) {
          <div class="card empty">
            <p>No machine profiles yet.</p>
            <p class="small">Open an exercise and add a machine, or confirm a suggestion in Review.</p>
            <a class="btn" routerLink="/review">Go to Review</a>
          </div>
        }
      }

      @if (brands().length) {
        <p class="small muted brands">Brands suggested when you add a machine: {{ brands().join(', ') }}. Any other brand or nickname works too.</p>
      }
    </main>
  `,
  styles: `
    .brand + .brand { margin-top: 28px; }
    .brand h2 { margin-bottom: 8px; }
    .n { font-size: 15px; color: var(--steel); font-weight: 600; font-variation-settings: normal; }
    .m { display: grid; grid-template-columns: minmax(180px, 1.3fr) minmax(140px, 1fr) 110px 150px; gap: 8px 16px; align-items: center; padding: 12px 18px; color: inherit; text-decoration: none; }
    .m:hover { background: var(--plate-2); }
    .m:hover .ex { text-decoration: underline; }
    .who { display: flex; flex-wrap: wrap; gap: 4px 8px; align-items: baseline; }
    .ex { color: var(--link); }
    .factor { font-variation-settings: var(--narrow); font-weight: 700; font-size: 17px; }
    .factor .chip { font-variation-settings: normal; font-size: 12px; }
    .brands { margin-top: 28px; max-width: 70ch; }
    @media (max-width: 700px) {
      .m { grid-template-columns: 1fr auto; padding: 12px 14px; }
      .who, .ex { grid-column: 1 / -1; }
      .sessions { text-align: left; }
    }
  `,
})
export class MachinesPage {
  private api = inject(Api);
  private session = inject(Session);
  readonly profiles = signal<Profile[]>([]);
  readonly brands = signal<string[]>([]);
  readonly loaded = signal(false);
  readonly error = signal<string | null>(null);
  readonly conf = confidenceLabel;
  fmtFactor = fmtFactor;

  readonly groups = computed(() => {
    const map = new Map<string, Profile[]>();
    for (const p of this.profiles()) {
      const b = p.brand?.trim() || 'Other';
      map.set(b, [...(map.get(b) ?? []), p]);
    }
    return [...map.entries()]
      .sort(([a], [b]) => (a === 'Other' ? 1 : b === 'Other' ? -1 : a.localeCompare(b)))
      .map(([brand, profiles]) => ({ brand, profiles }));
  });

  constructor() {
    effect(() => {
      this.session.version();
      this.api.profiles().then(r => {
        this.profiles.set(r.profiles);
        this.brands.set(r.brands);
        this.loaded.set(true);
      }).catch(e => this.error.set(errorMessage(e)));
    });
  }
}
