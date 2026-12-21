import { locale, t } from './i18n';
import { Confidence } from './models';

const dateFmt = new Intl.DateTimeFormat(locale, { day: 'numeric', month: 'short', year: 'numeric' });
const shortFmt = new Intl.DateTimeFormat(locale, { day: 'numeric', month: 'short' });

export function fmtDate(iso: string | null | undefined, short = false): string {
  if (!iso) return '—';
  return (short ? shortFmt : dateFmt).format(new Date(iso));
}

export function fmtKg(v: number | null | undefined, digits = 1): string {
  if (v == null) return '—';
  return `${Number(v.toFixed(digits))} kg`;
}

export function fmtFactor(f: number | null | undefined): string {
  if (f == null) return '—';
  return `×${f.toFixed(2)}`;
}

export function fmtPercent(ratio: number): string {
  const p = Math.round((ratio - 1) * 100);
  return `${p > 0 ? '+' : ''}${p}%`;
}

export const confidenceLabel: Record<Confidence, string> = {
  none: t('no data'),
  rough: t('rough'),
  fair: t('fair'),
  solid: t('solid'),
};

export function relative(iso: string | null | undefined): string {
  if (!iso) return t('never');
  const s = (Date.now() - new Date(iso).getTime()) / 1000;
  if (s < 60) return t('just now');
  if (s < 3600) return t('{n} min ago', { n: Math.round(s / 60) });
  if (s < 86400) return t('{n} h ago', { n: Math.round(s / 3600) });
  return fmtDate(iso);
}
