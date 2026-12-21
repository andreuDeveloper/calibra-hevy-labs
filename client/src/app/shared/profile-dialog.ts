import { Component, Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, errorMessage } from '../core/api';
import { Profile } from '../core/models';
import { TPipe } from '../core/i18n';
import { Session } from '../core/session';

export interface ProfileRequest {
  /** One profile is created per exercise (e.g. a gym change affects several). */
  templateIds: string[];
  heading: string;
  intro?: string;
  name?: string;
  tag?: string;
  confirmLabel?: string;
}

/** Asks for a machine name and creates the profile(s). Resolves with them, or null if cancelled. */
@Injectable({ providedIn: 'root' })
export class ProfileDialog {
  readonly request = signal<ProfileRequest | null>(null);
  private resolve?: (p: Profile[] | null) => void;

  open(req: ProfileRequest): Promise<Profile[] | null> {
    this.resolve?.(null);
    this.request.set(req);
    return new Promise(r => (this.resolve = r));
  }

  finish(result: Profile[] | null) {
    this.request.set(null);
    this.resolve?.(result);
    this.resolve = undefined;
  }
}

@Component({
  selector: 'app-profile-dialog',
  imports: [FormsModule, TPipe],
  template: `
    @if (dialog.request(); as req) {
      <div class="modal-backdrop" (click)="cancel()">
        <form class="modal stack" role="dialog" aria-modal="true" aria-labelledby="pd-title"
              (click)="$event.stopPropagation()" (ngSubmit)="save()">
          <h2 id="pd-title">{{ req.heading }}</h2>
          @if (req.intro) { <p class="muted small">{{ req.intro }}</p> }

          <label class="field">{{ 'Machine name' | t }}
            <input name="name" [ngModel]="name()" (ngModelChange)="name.set($event)" [readonly]="!!req.tag"
                   [placeholder]="'Matrix, VivaGym, the cable by the window…' | t" autocomplete="off" />
          </label>
          @if (tag()) {
            <p class="small muted">{{ 'In Hevy notes it is written as' | t }} <span class="tag">{{ fmt(tag()) }}</span>.</p>
          }

          @if (error()) { <div class="banner danger small">{{ error() }}</div> }

          <div class="row end">
            <button type="button" class="btn" (click)="cancel()">{{ 'Cancel' | t }}</button>
            <button type="submit" class="btn primary" [disabled]="saving() || !tag()">
              {{ saving() ? ('Saving…' | t) : (req.confirmLabel ?? ('Add machine' | t)) }}
            </button>
          </div>
        </form>
      </div>
    }
  `,
})
export class ProfileDialogComponent {
  readonly dialog = inject(ProfileDialog);
  private api = inject(Api);
  private session = inject(Session);

  readonly name = signal('');
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly fmt = tagText;

  /** A tag that came from a Hevy note stays as it is; otherwise it follows the name. */
  readonly tag = computed(() => slug(this.dialog.request()?.tag ?? this.name()));

  constructor() {
    effect(() => {
      const req = this.dialog.request();
      if (!req) return;
      untracked(() => {
        this.name.set(req.name ?? (req.tag ? titleCase(req.tag) : ''));
        this.error.set(null);
      });
    });
  }

  async save() {
    const req = this.dialog.request();
    if (!req || !this.tag()) return;
    this.saving.set(true);
    this.error.set(null);
    try {
      const body = { name: this.name().trim() || titleCase(this.tag()), tag: this.tag() };
      const created: Profile[] = [];
      for (const t of req.templateIds) created.push(await this.api.createProfile(t, body));
      this.session.changed();
      this.dialog.finish(created);
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.saving.set(false);
    }
  }

  cancel() {
    if (!this.saving()) this.dialog.finish(null);
  }
}

/** How a machine tag appears in a Hevy note. */
export function tagText(tag: string): string {
  return '#brand:' + tag;
}

function titleCase(tag: string): string {
  return tag.split('-').map(w => w.charAt(0).toUpperCase() + w.slice(1)).join(' ');
}

export function slug(s: string): string {
  return s
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .replace(/^#/, '')
    .replace(/^brand:/, '')
    .replace(/[^\p{L}\p{N}]+/gu, '-')
    .replace(/^-+|-+$/g, '');
}
