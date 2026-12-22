import { Pipe, PipeTransform, isDevMode } from '@angular/core';
import { ES } from './i18n-es';

/**
 * Two languages: English (the source text) and Spanish. The language is picked once at startup, from the
 * choice saved from the top bar or else the browser's preferred languages; changing it reloads the page.
 * Texts are looked up by their English wording, so a missing translation falls back to English.
 */
export type Lang = 'en' | 'es';
export const LANGS: { code: Lang; label: string }[] = [
  { code: 'en', label: 'English' },
  { code: 'es', label: 'Español' },
];

const STORAGE_KEY = 'calibra.lang';

function browserLangs(): readonly string[] {
  if (typeof navigator === 'undefined') return [];
  return navigator.languages?.length ? navigator.languages : [navigator.language];
}

function saved(): Lang | null {
  try {
    const v = localStorage.getItem(STORAGE_KEY);
    return v === 'en' || v === 'es' ? v : null;
  } catch {
    return null;
  }
}

function detect(): Lang {
  const s = saved();
  if (s) return s;
  for (const l of browserLangs()) {
    const code = l?.slice(0, 2).toLowerCase();
    if (code === 'es' || code === 'en') return code;
  }
  return 'en';
}

export const lang: Lang = detect();

/** Locale for dates and numbers: the browser's own variant of the chosen language when it has one (es-MX, en-GB…). */
export const locale: string = browserLangs().find(l => l?.toLowerCase().startsWith(lang)) ?? lang;


export function setLang(l: Lang | null) {
  try {
    if (l) localStorage.setItem(STORAGE_KEY, l);
    else localStorage.removeItem(STORAGE_KEY);
  } catch { /* private mode: the reload falls back to the browser language */ }
  location.reload();
}

/** Keys with {placeholders}, turned into patterns so messages built on the server ("#x is already…") translate too. */
const patterns = Object.entries(ES)
  .filter(([k]) => k.includes('{'))
  .map(([k, v]) => {
    const names: string[] = [];
    const source = k
      .split(/(\{\w+\})/)
      .map(part => {
        const m = /^\{(\w+)\}$/.exec(part);
        if (m) { names.push(m[1]); return '(.+?)'; }
        return part.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
      })
      .join('');
    return { re: new RegExp('^' + source + '$'), names, template: v };
  });

function fill(text: string, params?: Record<string, unknown>) {
  if (!params) return text;
  return text.replace(/\{(\w+)\}/g, (m, k) => (k in params ? String(params[k] ?? '') : m));
}

/** Translates an English text. Placeholders like {n} are filled from params. */
export function t(text: string | null | undefined, params?: Record<string, unknown>): string {
  if (text == null || text === '') return '';
  if (lang === 'en') return fill(text, params);
  const hit = ES[text];
  if (hit != null) return fill(hit, params);
  for (const p of patterns) {
    const m = p.re.exec(text);
    if (m) return fill(p.template, Object.fromEntries(p.names.map((n, i) => [n, m[i + 1]])));
  }
  if (isDevMode()) console.warn('[i18n] missing es:', text);
  return fill(text, params);
}

/** Picks the singular or plural text by n, and fills {n}. */
export function tn(n: number, one: string, other: string, params?: Record<string, unknown>): string {
  return t(n === 1 ? one : other, { n, ...params });
}

/** Template form: {{ 'Settings' | t }}, {{ 'Synced {when}' | t: { when: x } }}. */
@Pipe({ name: 't' })
export class TPipe implements PipeTransform {
  transform(text: string | null | undefined, params?: Record<string, unknown>): string {
    return t(text, params);
  }
}

/** Template form of tn: {{ n | tn: '{n} session' : '{n} sessions' }}. */
@Pipe({ name: 'tn' })
export class TnPipe implements PipeTransform {
  transform(n: number | null | undefined, one: string, other: string, params?: Record<string, unknown>): string {
    return tn(n ?? 0, one, other, params);
  }
}
