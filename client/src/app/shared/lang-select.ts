import { Component } from '@angular/core';
import { LANGS, Lang, lang, setLang, t } from '../core/i18n';

/**
 * Language switch for the dark top bar. With two languages a toggle beats a dropdown: one click, no OS list.
 * The active language is marked like the active nav tab (white, pin-yellow underline).
 */
@Component({
  selector: 'app-lang-select',
  template: `
    <div class="switch" role="group" [attr.aria-label]="label">
      @for (l of langs; track l.code) {
        <button
          type="button"
          [class.on]="l.code === current"
          [attr.aria-pressed]="l.code === current"
          [attr.aria-label]="l.label"
          [attr.lang]="l.code"
          [title]="l.label"
          (click)="pick(l.code)"
        >{{ l.code.toUpperCase() }}</button>
      }
    </div>
  `,
  styles: `
    :host { display: flex; align-items: center; align-self: center; padding-right: 12px; margin-right: 6px; border-right: 1px solid #3c5060; }
    .switch { display: inline-flex; gap: 2px; }
    button {
      background: none; border: none; cursor: pointer; font: inherit;
      font-size: 12px; font-weight: 700; letter-spacing: 0.06em; line-height: 1;
      color: #7f909c; padding: 6px 6px 5px; border-bottom: 2px solid transparent; border-radius: 0;
    }
    button:hover { color: #fff; }
    button.on { color: #fff; border-bottom-color: var(--pin); cursor: default; }
    button:focus-visible { outline: 2px solid var(--pin); outline-offset: 2px; border-radius: 2px; }
  `,
})
export class LangSelect {
  readonly langs = LANGS;
  readonly current = lang;
  readonly label = t('Language');

  pick(v: Lang) {
    if (v !== lang) setLang(v);
  }
}
