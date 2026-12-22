import { Component, computed, effect, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Api, errorMessage } from '../core/api';
import { fmtDate, relative } from '../core/format';
import { NoteWrite } from '../core/models';
import { TPipe, t, tn } from '../core/i18n';
import { Session } from '../core/session';

@Component({
  selector: 'app-settings',
  imports: [TPipe],
  template: `
    <main class="container narrow">
      <div class="page-head"><h1>{{ 'Account' | t }}</h1></div>
      @if (error()) { <div class="banner danger">{{ error() }}</div> }
      @if (message()) { <div class="banner">{{ message() }}</div> }

      <section class="card">
        <h2>{{ 'Hevy connection' | t }}</h2>
        @if (session.me(); as me) {
          <p>
            @if (me.isDemo) {
              {{ 'You are using sample data. It is deleted automatically after a day.' | t }}
            } @else {
              {{ 'Connected to Hevy as' | t }} <strong>{{ me.username }}</strong>. {{ 'Last sync {when}.' | t: { when: relative(me.lastSyncAt) } }}
            }
          </p>
          <div class="row">
            @if (!me.isDemo) { <button class="btn" (click)="session.sync()" [disabled]="me.syncing">{{ (me.syncing ? 'Syncing…' : 'Sync now') | t }}</button> }
            <button class="btn" (click)="logout()">{{ 'Sign out' | t }}</button>
            <button class="btn danger" (click)="deleteAccount()">{{ (me.isDemo ? 'End demo' : 'Disconnect and delete my data') | t }}</button>
          </div>
          @if (!me.isDemo) {
            <p class="small muted gap">{{ "Deleting removes everything Calibra stored: profiles, assignments and cached workouts. Tags already written to your Hevy notes stay there. You can also revoke Calibra's access from Hevy." | t }}</p>
          }
        }
      </section>

      <section class="card">
        <div class="row between">
          <h2>{{ 'Write history' | t }}</h2>
          @if (active().length) {
            <button class="btn small" (click)="undoAll()" [disabled]="busy()">
              {{ (progress() ? 'Undoing {done} of {total}…' : 'Undo all') | t: { done: progress(), total: active().length } }}
            </button>
          }
        </div>
        <p class="small muted">{{ 'Every note Calibra changed in Hevy. Undo restores the original note, as long as you have not edited it since.' | t }}</p>
        @if (writes().length === 0) {
          <p class="small muted">{{ 'Nothing written yet.' | t }}</p>
        } @else {
          <div class="table-wrap">
            <table>
              <thead><tr><th>{{ 'Exercise' | t }}</th><th>{{ 'Note' | t }}</th><th>{{ 'Written' | t }}</th><th></th></tr></thead>
              <tbody>
                @for (w of writes(); track w.id) {
                  <tr>
                    <td class="small">{{ w.exerciseTitle }}<br /><span class="muted">{{ fmtDate(w.workoutDate) }}</span></td>
                    <td class="note-diff"><span class="old">{{ w.originalNotes.join(' / ') || ('(no note)' | t) }}</span><br /><span class="new">{{ w.newNotes.join(' / ') }}</span></td>
                    <td class="small muted">{{ relative(w.writtenAt) }}</td>
                    <td class="num">
                      @if (w.revertedAt) { <span class="chip">{{ 'undone' | t }}</span> }
                      @else { <button class="btn small" (click)="undo(w)" [disabled]="busy()">{{ 'Undo' | t }}</button> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      </section>

      <section class="about small muted">
        <p>{{ 'Calibra reads your workouts through the Hevy API. It writes to Hevy only when you confirm, and only the exercise note. Your data is never sold or used to train AI models.' | t }}</p>
        <p>{{ 'Independent project, not affiliated with or endorsed by Hevy.' | t }}</p>
      </section>
    </main>
  `,
  styles: `
    .narrow { max-width: 820px; }
    .gap { margin-top: 10px; }
    .about { padding: 8px 0; max-width: 65ch; }
  `,
})
export class SettingsPage {
  readonly session = inject(Session);
  private api = inject(Api);
  private router = inject(Router);

  readonly writes = signal<NoteWrite[]>([]);
  readonly error = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly busy = signal(false);
  readonly progress = signal(0);
  /** Writes still in effect in Hevy, newest first. */
  readonly active = computed(() =>
    this.writes().filter(w => !w.revertedAt).sort((a, b) => b.writtenAt.localeCompare(a.writtenAt)));
  fmtDate = fmtDate;
  relative = relative;

  constructor() {
    effect(() => {
      this.session.version();
      this.api.writes().then(w => this.writes.set(w)).catch(e => this.error.set(errorMessage(e)));
    });
  }

  async undo(w: NoteWrite) {
    this.busy.set(true);
    this.error.set(null);
    try {
      const r = await this.api.undoWrite(w.id);
      if (r.status === 'written') this.message.set(t('Original note restored in Hevy.'));
      else this.error.set(t(r.message ?? 'Could not undo.'));
      this.session.changed();
    } catch (e) { this.error.set(errorMessage(e)); }
    finally { this.busy.set(false); }
  }

  /** Restores every note still carrying a Calibra change, newest first so stacked writes unwind in order. */
  async undoAll() {
    const list = this.active();
    if (!list.length) return;
    if (!confirm(t('Restore the original note of {n} exercises in Hevy? Calibra skips any note you edited since.', { n: list.length }))) return;
    this.busy.set(true);
    this.error.set(null);
    this.message.set(null);
    let restored = 0;
    const skipped: string[] = [];
    try {
      for (const w of list) {
        this.progress.set(restored + skipped.length + 1);
        try {
          const r = await this.api.undoWrite(w.id);
          if (r.status === 'written' || r.status === 'unchanged') restored++;
          else skipped.push(`${w.exerciseTitle}: ${t(r.message ?? 'Could not undo.')}`);
          if (r.status === 'error') break;
        } catch (e) {
          skipped.push(`${w.exerciseTitle}: ${errorMessage(e)}`);
          break;
        }
      }
    } finally {
      this.progress.set(0);
      this.busy.set(false);
      this.session.changed();
    }
    this.message.set(tn(restored, '{n} note restored in Hevy.', '{n} notes restored in Hevy.'));
    if (skipped.length) this.error.set(skipped.join(' · '));
  }

  async logout() {
    await this.api.logout();
    this.session.me.set(null);
    await this.session.load();
    await this.router.navigateByUrl('/welcome');
  }

  async deleteAccount() {
    const demo = this.session.me()?.isDemo;
    if (!demo && !confirm(t('Delete everything Calibra stored about you and disconnect Hevy? This cannot be undone.'))) return;
    await this.api.deleteAccount();
    this.session.me.set(null);
    await this.session.load();
    await this.router.navigateByUrl('/welcome');
  }
}
