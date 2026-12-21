import { Component } from '@angular/core';
import { LANGS, lang, setLang, t } from '../core/i18n';

/** Language picker for the dark top bar. Starts on the browser language; a choice is remembered. */
@Component({
  selector: 'app-lang-select',
  template: `
    <label class="lang">
      <span class="sr-only">{{ label }}</span>
      <select (change)="pick($any($event.target).value)">
        @for (l of langs; track l.code) {
          <option [value]="l.code" [selected]="l.code === current" [attr.lang]="l.code">{{ l.code.toUpperCase() }} · {{ l.label }}</option>
        }
      </select>
      <span class="code" aria-hidden="true">{{ current.toUpperCase() }}</span>
    </label>
  `,
  styles: `
    :host { display: flex; align-items: center; }
    .lang { position: relative; display: inline-flex; align-items: center; }
    .code {
      pointer-events: none; font-size: 12px; font-weight: 700; letter-spacing: 0.04em; color: #cfd8de;
      border: 1px solid #3c5060; border-radius: var(--r); padding: 4px 18px 4px 8px; line-height: 1.2;
    }
    .code::after {
      content: ""; position: absolute; right: 7px; top: 50%; width: 5px; height: 5px; margin-top: -4px;
      border-right: 1.5px solid currentColor; border-bottom: 1.5px solid currentColor; transform: rotate(45deg);
    }
    select { position: absolute; inset: 0; opacity: 0; cursor: pointer; font-size: 16px; width: 100%; }
    .lang:hover .code { border-color: #aab7c0; color: #fff; }
    select:focus-visible + .code { outline: 2px solid var(--pin); outline-offset: 2px; }
    .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); white-space: nowrap; }
  `,
})
export class LangSelect {
  readonly langs = LANGS;
  readonly current = lang;
  readonly label = t('Language');

  pick(v: string) {
    if ((v === 'en' || v === 'es') && v !== lang) setLang(v);
  }
}
