import { Component, Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { Api, errorMessage } from '../core/api';
import { fmtDate } from '../core/format';
import { WriteItem, WritePreview, WriteResult } from '../core/models';
import { TPipe, TnPipe } from '../core/i18n';
import { Session } from '../core/session';

/** Opens the "write tags to Hevy" dialog from anywhere. */
@Injectable({ providedIn: 'root' })
export class WriteDialog {
  readonly request = signal<WriteItem[] | 'all' | null>(null);
  open(items: WriteItem[] | 'all') {
    if (items !== 'all' && items.length === 0) return;
    this.request.set(items);
  }
  close() { this.request.set(null); }
}

@Component({
  selector: 'app-write-dialog',
  imports: [TPipe, TnPipe],
  template: `
    @if (dialog.request()) {
      <div class="modal-backdrop" (click)="close()">
        <div class="modal" role="dialog" aria-modal="true" aria-labelledby="wd-title" (click)="$event.stopPropagation()">
          <h2 id="wd-title">{{ 'Write machine tags to Hevy' | t }}</h2>

          @if (loading()) {
            <p class="muted">{{ 'Preparing the changes…' | t }}</p>
          } @else if (error()) {
            <div class="banner danger">{{ error() }}</div>
          } @else if (results(); as r) {
            <div class="banner" [class.warn]="failed() > 0">
              {{ '{written} written, {unchanged} already up to date, {failed} not written' | t: { written: written(), unchanged: unchanged(), failed: failed() } }}
            </div>
            @if (failed() > 0) {
              <ul class="small">
                @for (x of r; track $index) {
                  @if (x.status === 'skipped' || x.status === 'error') {
                    <li>{{ x.message | t }}</li>
                  }
                }
              </ul>
            }
            <p class="small muted">{{ 'Every change is logged in the write history in Settings, where you can undo it.' | t }}</p>
            <div class="row" style="justify-content:flex-end"><button class="btn primary" (click)="close()">{{ 'Done' | t }}</button></div>
          } @else if (preview(); as p) {
            @if (toWrite().length === 0) {
              <p>{{ 'Nothing to write: every selected note already has the right tag.' | t }}</p>
              <div class="row" style="justify-content:flex-end"><button class="btn" (click)="close()">{{ 'Close' | t }}</button></div>
            } @else {
              <p>
                {{ toWrite().length | tn: 'Calibra will add the machine tag to the note of {n} exercise.' : 'Calibra will add the machine tag to the note of {n} exercises.' }}
                {{ 'Sets, weights and the rest of each note stay as they are.' | t }}
                @if (p.isDemo) { <span class="chip accent">{{ 'Demo: nothing is sent to Hevy' | t }}</span> }
              </p>

              <div class="list">
                @for (i of p.items.slice(0, shown()); track i.workoutId + i.exerciseIndex) {
                  <div class="item" [class.skip]="i.skipReason">
                    <div class="row between small">
                      <strong>{{ i.exerciseTitle }}</strong>
                      <span class="muted">{{ fmt(i.date) }}</span>
                    </div>
                    @if (i.skipReason) {
                      <div class="small muted">{{ i.skipReason | t }}</div>
                    } @else {
                      <div class="note-diff">
                        <span class="old">{{ i.currentNotes.join(' / ') || ('(no note)' | t) }}</span><br />
                        <span class="new">{{ i.newNotes.join(' / ') || ('(no note)' | t) }}</span>
                      </div>
                    }
                  </div>
                }
                @if (p.items.length > shown()) {
                  <button class="btn small ghost" (click)="shown.set(p.items.length)">{{ 'Show all {n}' | t: { n: p.items.length } }}</button>
                }
              </div>

              @if (p.privacyUnknown) {
                <label class="row banner warn small" style="align-items:flex-start">
                  <input type="checkbox" [checked]="ackPrivacy()" (change)="ackPrivacy.set($any($event.target).checked)" />
                  <span>
                    {{ "Hevy's API does not tell Calibra whether these workouts are private, and an update without that field saves the workout with Hevy's default (public). Tick this if your workouts are public or you accept that." | t }}
                  </span>
                </label>
              }

              <div class="row" style="justify-content:flex-end; margin-top:12px">
                <button class="btn" (click)="close()" [disabled]="applying()">{{ 'Cancel' | t }}</button>
                <button class="btn primary" (click)="apply()" [disabled]="applying() || (p.privacyUnknown && !ackPrivacy())">
                  {{ applying() ? ('Writing…' | t) : (toWrite().length | tn: 'Write {n} tag' : 'Write {n} tags') }}
                </button>
              </div>
            }
          }
        </div>
      </div>
    }
  `,
  styles: `
    .list { display: flex; flex-direction: column; gap: 8px; margin: 12px 0; max-height: 45vh; overflow: auto; }
    .item { border: 1px solid var(--line); border-radius: var(--r); padding: 8px 10px; }
    .item.skip { opacity: 0.7; }
  `,
})
export class WriteDialogComponent {
  readonly dialog = inject(WriteDialog);
  private api = inject(Api);
  private session = inject(Session);

  readonly loading = signal(false);
  readonly applying = signal(false);
  readonly error = signal<string | null>(null);
  readonly preview = signal<WritePreview | null>(null);
  readonly results = signal<WriteResult[] | null>(null);
  readonly ackPrivacy = signal(false);
  readonly shown = signal(25);

  readonly toWrite = computed(() => (this.preview()?.items ?? []).filter(i => !i.skipReason));
  readonly written = computed(() => (this.results() ?? []).filter(r => r.status === 'written').length);
  readonly unchanged = computed(() => (this.results() ?? []).filter(r => r.status === 'unchanged').length);
  readonly failed = computed(() => (this.results() ?? []).filter(r => r.status === 'skipped' || r.status === 'error').length);

  fmt = (d: string) => fmtDate(d);

  constructor() {
    // Load the preview whenever a new request comes in.
    effect(() => {
      const req = this.dialog.request();
      untracked(() => (req ? this.load(req) : this.reset()));
    });
  }

  private async load(req: WriteItem[] | 'all') {
    this.reset();
    this.loading.set(true);
    try {
      this.preview.set(await this.api.previewWrites(req));
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.loading.set(false);
    }
  }

  async apply() {
    this.applying.set(true);
    try {
      const items = this.toWrite().map(i => ({ workoutId: i.workoutId, exerciseIndex: i.exerciseIndex }));
      const results: WriteResult[] = [];
      for (let i = 0; i < items.length; i += 200) {
        results.push(...(await this.api.applyWrites(items.slice(i, i + 200), this.ackPrivacy())));
      }
      this.results.set(results);
      this.session.changed();
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.applying.set(false);
    }
  }

  close() {
    if (this.applying()) return;
    this.dialog.close();
    this.reset();
  }

  private reset() {
    this.preview.set(null);
    this.results.set(null);
    this.error.set(null);
    this.ackPrivacy.set(false);
    this.shown.set(25);
  }
}
