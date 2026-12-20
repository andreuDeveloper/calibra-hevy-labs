import { Component, Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, errorMessage } from '../core/api';
import { Profile } from '../core/models';
import { Session } from '../core/session';

export interface ProfileRequest {
  /** One profile is created per exercise (e.g. a gym change affects several). */
  templateIds: string[];
  heading: string;
  intro?: string;
  name?: string;
  brand?: string;
  tag?: string;
  confirmLabel?: string;
}

/** Asks for a machine (brand, model, tag) and creates the profile(s). Resolves with them, or null if cancelled. */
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
  imports: [FormsModule],
  template: `
    @if (dialog.request(); as req) {
      <div class="modal-backdrop" (click)="cancel()">
        <form class="modal stack" role="dialog" aria-modal="true" aria-labelledby="pd-title"
              (click)="$event.stopPropagation()" (ngSubmit)="save()">
          <h2 id="pd-title">{{ req.heading }}</h2>
          @if (req.intro) { <p class="muted small">{{ req.intro }}</p> }

          <div class="grid2">
            <label class="field">Brand
              <input name="brand" [ngModel]="brand()" (ngModelChange)="brand.set($event)" list="brand-list"
                     placeholder="Matrix, Hammer Strength…" autocomplete="off" />
            </label>
            <label class="field">Model <span class="small">(optional)</span>
              <input name="model" [ngModel]="model()" (ngModelChange)="model.set($event)" placeholder="Versa, Select…" autocomplete="off" />
            </label>
          </div>
          <datalist id="brand-list">
            @for (b of brands(); track b) { <option [value]="b"></option> }
          </datalist>

          <label class="field">Name shown in Calibra
            <input name="name" [ngModel]="name()" (ngModelChange)="name.set($event); nameTouched = true"
                   [placeholder]="suggestedName() || 'My hometown cable'" />
          </label>
          <label class="field">Tag for Hevy notes
            <div class="row">
              <span class="tag">#</span>
              <input class="grow mono" name="tag" [ngModel]="tag()" (ngModelChange)="tag.set($event); tagTouched = true"
                     [placeholder]="suggestedTag() || 'matrix'" autocomplete="off" />
            </div>
          </label>
          <p class="small muted">
            Write <span class="tag">#{{ effectiveTag() || 'tag' }}</span> in the exercise note in Hevy and Calibra assigns that session to this machine.
            Keep it short: you type it at the gym.
          </p>

          @if (error()) { <div class="banner danger small">{{ error() }}</div> }

          <div class="row" style="justify-content:flex-end">
            <button type="button" class="btn" (click)="cancel()">Cancel</button>
            <button type="submit" class="btn primary" [disabled]="saving() || (!effectiveName() && !effectiveTag())">
              {{ saving() ? 'Saving…' : (req.confirmLabel ?? 'Create profile') }}
            </button>
          </div>
        </form>
      </div>
    }
  `,
  styles: `.grid2 { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; } @media (max-width: 480px) { .grid2 { grid-template-columns: 1fr; } }`,
})
export class ProfileDialogComponent {
  readonly dialog = inject(ProfileDialog);
  private api = inject(Api);
  private session = inject(Session);

  readonly brands = signal<string[]>([]);
  readonly brand = signal('');
  readonly model = signal('');
  readonly name = signal('');
  readonly tag = signal('');
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  nameTouched = false;
  tagTouched = false;

  readonly suggestedName = computed(() => [this.brand().trim(), this.model().trim()].filter(Boolean).join(' '));
  readonly suggestedTag = computed(() => slug([this.brand(), this.model()].filter(s => s.trim()).join('-')));
  readonly effectiveName = computed(() => this.name().trim() || this.suggestedName() || this.tag().trim());
  readonly effectiveTag = computed(() => slug(this.tag()) || this.suggestedTag() || slug(this.name()));

  constructor() {
    effect(() => {
      const req = this.dialog.request();
      if (!req) return;
      untracked(() => {
        this.brand.set(req.brand ?? '');
        this.model.set('');
        this.name.set(req.name ?? '');
        this.tag.set(req.tag ?? '');
        this.error.set(null);
        this.nameTouched = !!req.name;
        this.tagTouched = !!req.tag;
        if (this.brands().length === 0) this.api.profiles().then(r => this.brands.set(r.brands)).catch(() => {});
      });
    });
  }

  async save() {
    const req = this.dialog.request();
    if (!req) return;
    this.saving.set(true);
    this.error.set(null);
    try {
      const body = {
        name: this.effectiveName(),
        brand: this.brand().trim() || undefined,
        model: this.model().trim() || undefined,
        tag: this.effectiveTag(),
      };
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

export function slug(s: string): string {
  return s
    .normalize('NFD')
    .replace(/[̀-ͯ]/g, '')
    .toLowerCase()
    .replace(/^#/, '')
    .replace(/[^\p{L}\p{N}]+/gu, '-')
    .replace(/^-+|-+$/g, '');
}
