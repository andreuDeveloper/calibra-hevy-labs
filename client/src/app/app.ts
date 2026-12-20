import { Component, computed, effect, inject, signal } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Api } from './core/api';
import { relative } from './core/format';
import { Session } from './core/session';
import { ProfileDialogComponent } from './shared/profile-dialog';
import { WriteDialog, WriteDialogComponent } from './shared/write-dialog';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, WriteDialogComponent, ProfileDialogComponent],
  template: `
    @if (session.authenticated()) {
      <header class="frame">
        <div class="inner">
          <a routerLink="/" class="wordmark" aria-label="Calibra, exercises">Calibra</a>
          <nav class="desktop" aria-label="Main">
            <a routerLink="/" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }">Exercises</a>
            <a routerLink="/review" routerLinkActive="active">Review @if (reviewCount()) { <span class="count">{{ reviewCount() }}</span> }</a>
            <a routerLink="/converter" routerLinkActive="active">Converter</a>
            <a routerLink="/machines" routerLinkActive="active">Machines</a>
            <a routerLink="/settings" routerLinkActive="active">Settings</a>
          </nav>
          <div class="status">
            @if (me()?.isDemo) {
              <span>Sample data</span>
            } @else if (me()?.syncing) {
              <span>Syncing with Hevy…</span>
            } @else {
              <button class="sync" (click)="session.sync()">Synced {{ lastSync() }}</button>
            }
          </div>
        </div>
      </header>

      @if (me()?.syncError || pending() > 0) {
        <div class="container notices">
          @if (me()?.syncError) {
            <div class="banner warn small">{{ me()?.syncError }}
              @if (!me()?.connected) { <a href="/auth/login">Sign in with Hevy again</a> }
            </div>
          }
          @if (pending() > 0) {
            <div class="banner row between">
              <span>{{ pending() }} session{{ pending() === 1 ? '' : 's' }} you confirmed still lack the machine tag in Hevy.</span>
              <button class="btn small primary" (click)="writeDialog.open('all')">Check and write tags</button>
            </div>
          }
        </div>
      }
    }

    <router-outlet />

    @if (session.authenticated()) {
      <nav class="bottom" aria-label="Main">
        <a routerLink="/" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }">Exercises</a>
        <a routerLink="/review" routerLinkActive="active">Review @if (reviewCount()) { <span class="count">{{ reviewCount() }}</span> }</a>
        <a routerLink="/converter" routerLinkActive="active">Convert</a>
        <a routerLink="/machines" routerLinkActive="active">Machines</a>
        <a routerLink="/settings" routerLinkActive="active">Settings</a>
      </nav>
    }

    <app-write-dialog />
    <app-profile-dialog />
  `,
  styles: `
    .frame { background: var(--frame); color: #e4e9ec; position: sticky; top: 0; z-index: 10; border-bottom: 3px solid var(--frame-2); }
    .inner { max-width: 1040px; margin: 0 auto; padding: 0 20px; display: flex; align-items: stretch; gap: 28px; min-height: 56px; }
    .wordmark {
      align-self: center; color: #fff; text-decoration: none;
      font-variation-settings: "wdth" 62; font-weight: 850; font-size: 26px; letter-spacing: 0.01em;
    }
    .wordmark::after { content: ""; display: inline-block; width: 8px; height: 8px; border-radius: 50%; background: var(--pin); margin-left: 3px; vertical-align: 2px; }
    nav.desktop { display: flex; gap: 4px; flex: 1; }
    nav.desktop a {
      display: flex; align-items: center; gap: 6px; padding: 0 12px;
      color: #aab7c0; text-decoration: none; font-weight: 600; border-bottom: 3px solid transparent; margin-bottom: -3px;
    }
    nav.desktop a:hover { color: #fff; }
    nav.desktop a.active { color: #fff; border-bottom-color: var(--pin); }
    .count {
      background: var(--pin); color: var(--pin-ink); font-size: 12px; font-weight: 750;
      min-width: 20px; height: 20px; padding: 0 5px; border-radius: 10px; display: inline-flex; align-items: center; justify-content: center;
    }
    .status { margin-left: auto; align-self: center; font-size: 13px; color: #aab7c0; }
    .sync { background: none; border: 1px solid #3c5060; color: #cfd8de; font: inherit; border-radius: var(--r); padding: 5px 10px; cursor: pointer; }
    .sync:hover { border-color: #aab7c0; color: #fff; }
    .notices { padding-top: 16px; padding-bottom: 0; display: flex; flex-direction: column; gap: 8px; }
    nav.bottom {
      display: none; position: fixed; bottom: 0; left: 0; right: 0; z-index: 10;
      background: var(--frame); padding: 0 4px env(safe-area-inset-bottom);
      justify-content: space-around;
    }
    nav.bottom a {
      color: #aab7c0; text-decoration: none; font-size: 13px; font-weight: 600;
      padding: 12px 4px 10px; border-top: 3px solid transparent; display: flex; align-items: center; gap: 4px;
    }
    nav.bottom a.active { color: #fff; border-top-color: var(--pin); }
    @media (max-width: 760px) {
      nav.desktop, .status { display: none; }
      nav.bottom { display: flex; }
      .inner { min-height: 50px; }
    }
  `,
})
export class App {
  readonly session = inject(Session);
  readonly writeDialog = inject(WriteDialog);
  private api = inject(Api);

  readonly me = this.session.me;
  readonly reviewCount = signal(0);
  readonly pending = signal(0);
  readonly lastSync = computed(() => relative(this.me()?.lastSyncAt));

  constructor() {
    this.session.load().catch(() => {});
    effect(() => {
      this.session.version();
      if (!this.session.authenticated()) return;
      this.api.overview().then(o => {
        this.reviewCount.set(o.reviewCount);
        this.pending.set(o.pendingWrites);
      }).catch(() => {});
    });
  }
}
