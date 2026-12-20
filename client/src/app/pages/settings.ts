import { Component, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { Api, errorMessage } from '../core/api';
import { fmtDate, relative } from '../core/format';
import { Alias, NoteWrite } from '../core/models';
import { Session } from '../core/session';
import { WriteDialog } from '../shared/write-dialog';

@Component({
  selector: 'app-settings',
  imports: [FormsModule],
  template: `
    <main class="container narrow">
      <div class="page-head"><h1>Settings</h1></div>
      @if (error()) { <div class="banner danger">{{ error() }}</div> }
      @if (message()) { <div class="banner">{{ message() }}</div> }

      <section class="card">
        <h2>Account</h2>
        @if (session.me(); as me) {
          <p>
            @if (me.isDemo) {
              You are using sample data. It is deleted automatically after a day.
            } @else {
              Connected to Hevy as <strong>{{ me.username }}</strong>. Last sync {{ relative(me.lastSyncAt) }}.
            }
          </p>
          <div class="row">
            @if (!me.isDemo) { <button class="btn" (click)="session.sync()" [disabled]="me.syncing">{{ me.syncing ? 'Syncing…' : 'Sync now' }}</button> }
            <button class="btn" (click)="writeDialog.open('all')">Write pending tags</button>
            <button class="btn" (click)="logout()">Sign out</button>
            <button class="btn danger" (click)="deleteAccount()">{{ me.isDemo ? 'End demo' : 'Disconnect and delete my data' }}</button>
          </div>
          @if (!me.isDemo) {
            <p class="small muted gap">Deleting removes everything Calibra stored: profiles, assignments and cached workouts. Tags already written to your Hevy notes stay there. You can also revoke Calibra's access from Hevy.</p>
          }
        }
      </section>

      <section class="card">
        <h2>Tag aliases</h2>
        <p class="small muted">Short forms you can type at the gym, like <span class="tag">#mtx</span> for <span class="tag">#matrix</span>.</p>
        <form class="alias-form" (ngSubmit)="addAlias()">
          <label class="field">Short form
            <div class="hash"><span>#</span><input name="alias" [ngModel]="aliasFrom()" (ngModelChange)="aliasFrom.set($event)" placeholder="mtx" /></div>
          </label>
          <label class="field">means
            <div class="hash"><span>#</span><input name="tag" [ngModel]="aliasTo()" (ngModelChange)="aliasTo.set($event)" placeholder="matrix" /></div>
          </label>
          <button class="btn" type="submit" [disabled]="!aliasFrom() || !aliasTo()">Add alias</button>
        </form>
        @if (aliases().length) {
          <table class="aliases">
            <tbody>
              @for (a of aliases(); track a.alias) {
                <tr><td><span class="tag">#{{ a.alias }}</span> <span class="muted">means</span> <span class="tag">#{{ a.tag }}</span></td>
                  <td class="num"><button class="btn small ghost" (click)="removeAlias(a)">Remove</button></td></tr>
              }
            </tbody>
          </table>
        }
      </section>

      <section class="card">
        <h2>Write history</h2>
        <p class="small muted">Every note Calibra changed in Hevy. Undo restores the original note, as long as you have not edited it since.</p>
        @if (writes().length === 0) {
          <p class="small muted">Nothing written yet.</p>
        } @else {
          <div class="table-wrap">
            <table>
              <thead><tr><th>Exercise</th><th>Note</th><th>Written</th><th></th></tr></thead>
              <tbody>
                @for (w of writes(); track w.id) {
                  <tr>
                    <td class="small">{{ w.exerciseTitle }}<br /><span class="muted">{{ fmtDate(w.workoutDate) }}</span></td>
                    <td class="note-diff"><span class="old">{{ w.originalNotes.join(' / ') || '(no note)' }}</span><br /><span class="new">{{ w.newNotes.join(' / ') }}</span></td>
                    <td class="small muted">{{ relative(w.writtenAt) }}</td>
                    <td class="num">
                      @if (w.revertedAt) { <span class="chip">undone</span> }
                      @else { <button class="btn small" (click)="undo(w)" [disabled]="busy()">Undo</button> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      </section>

      <section class="about small muted">
        <p>Calibra reads your workouts through the Hevy API. It writes to Hevy only when you confirm, and only the exercise note. Your data is never sold or used to train AI models.</p>
        <p>Independent project, not affiliated with or endorsed by Hevy.</p>
      </section>
    </main>
  `,
  styles: `
    .narrow { max-width: 820px; }
    .gap { margin-top: 10px; }
    .alias-form { display: flex; flex-wrap: wrap; gap: 12px; align-items: flex-end; margin: 12px 0 4px; }
    .hash { display: flex; align-items: center; gap: 4px; font-weight: 650; }
    .hash input { width: 150px; }
    .aliases { margin-top: 12px; }
    .about { padding: 8px 0; max-width: 65ch; }
  `,
})
export class SettingsPage {
  readonly session = inject(Session);
  readonly writeDialog = inject(WriteDialog);
  private api = inject(Api);
  private router = inject(Router);

  readonly aliases = signal<Alias[]>([]);
  readonly writes = signal<NoteWrite[]>([]);
  readonly aliasFrom = signal('');
  readonly aliasTo = signal('');
  readonly error = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly busy = signal(false);
  fmtDate = fmtDate;
  relative = relative;

  constructor() {
    effect(() => {
      this.session.version();
      this.api.aliases().then(a => this.aliases.set(a)).catch(e => this.error.set(errorMessage(e)));
      this.api.writes().then(w => this.writes.set(w)).catch(e => this.error.set(errorMessage(e)));
    });
  }

  async addAlias() {
    try {
      await this.api.addAlias(this.aliasFrom(), this.aliasTo());
      this.aliasFrom.set('');
      this.aliasTo.set('');
      this.session.changed();
    } catch (e) { this.error.set(errorMessage(e)); }
  }

  async removeAlias(a: Alias) {
    try { await this.api.deleteAlias(a.alias); this.session.changed(); }
    catch (e) { this.error.set(errorMessage(e)); }
  }

  async undo(w: NoteWrite) {
    this.busy.set(true);
    this.error.set(null);
    try {
      const r = await this.api.undoWrite(w.id);
      if (r.status === 'written') this.message.set('Original note restored in Hevy.');
      else this.error.set(r.message ?? 'Could not undo.');
      this.session.changed();
    } catch (e) { this.error.set(errorMessage(e)); }
    finally { this.busy.set(false); }
  }

  async logout() {
    await this.api.logout();
    this.session.me.set(null);
    await this.session.load();
    await this.router.navigateByUrl('/welcome');
  }

  async deleteAccount() {
    const demo = this.session.me()?.isDemo;
    if (!demo && !confirm('Delete everything Calibra stored about you and disconnect Hevy? This cannot be undone.')) return;
    await this.api.deleteAccount();
    this.session.me.set(null);
    await this.session.load();
    await this.router.navigateByUrl('/welcome');
  }
}
