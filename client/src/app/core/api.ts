import { HttpClient, HttpInterceptorFn, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { t } from './i18n';
import {
  Alias, ConvertResult, ExerciseDetail, Me, NoteWrite, Overview, Profile, Review,
  WriteItem, WritePreview, WriteResult,
} from './models';

/** State-changing API calls carry this header; the server rejects them otherwise (CSRF defence). */
export const csrfInterceptor: HttpInterceptorFn = (req, next) =>
  req.method === 'GET' ? next(req) : next(req.clone({ setHeaders: { 'X-Calibra': '1' } }));

@Injectable({ providedIn: 'root' })
export class Api {
  private http = inject(HttpClient);

  private get<T>(url: string, params?: HttpParams) {
    return firstValueFrom(this.http.get<T>(url, { params }));
  }
  private post<T>(url: string, body: unknown = {}) {
    return firstValueFrom(this.http.post<T>(url, body));
  }

  me() { return this.get<Me>('/api/me'); }
  startDemo() { return this.post<void>('/api/demo'); }
  logout() { return this.post<void>('/api/logout'); }
  deleteAccount() { return firstValueFrom(this.http.delete<void>('/api/account')); }
  sync() { return this.post<void>('/api/sync'); }

  overview() { return this.get<Overview>('/api/overview'); }
  exercise(templateId: string) { return this.get<ExerciseDetail>(`/api/exercises/${encodeURIComponent(templateId)}`); }
  review() { return this.get<Review>('/api/review'); }
  dismiss(key: string) { return this.post<void>('/api/review/dismiss', { key }); }

  profiles() { return this.get<{ profiles: Profile[]; brands: string[] }>('/api/profiles'); }
  createProfile(templateId: string, body: { name?: string; brand?: string; model?: string; tag?: string }) {
    return this.post<Profile>(`/api/exercises/${encodeURIComponent(templateId)}/profiles`, body);
  }
  updateProfile(id: string, body: { name?: string; brand?: string; model?: string; tag?: string }) {
    return firstValueFrom(this.http.put<Profile>(`/api/profiles/${id}`, body));
  }
  deleteProfile(id: string) { return firstValueFrom(this.http.delete<void>(`/api/profiles/${id}`)); }

  assign(items: WriteItem[], profileId: string | null) {
    return this.post<{ needsWrite: WriteItem[] }>('/api/assignments', { items, profileId });
  }

  aliases() { return this.get<Alias[]>('/api/aliases'); }
  addAlias(alias: string, tag: string) { return this.post<Alias>('/api/aliases', { alias, tag }); }
  deleteAlias(alias: string) { return firstValueFrom(this.http.delete<void>(`/api/aliases/${encodeURIComponent(alias)}`)); }

  convert(templateId: string, from: string | null, to: string | null, weight: number) {
    let p = new HttpParams().set('templateId', templateId).set('weight', weight);
    if (from) p = p.set('from', from);
    if (to) p = p.set('to', to);
    return this.get<ConvertResult>('/api/convert', p);
  }

  previewWrites(items: WriteItem[] | 'all') {
    return this.post<WritePreview>('/api/writes/preview', items === 'all' ? { all: true } : { items });
  }
  applyWrites(items: WriteItem[], acknowledgePrivacy: boolean) {
    return this.post<WriteResult[]>('/api/writes/apply', { items, acknowledgePrivacy });
  }
  writes() { return this.get<NoteWrite[]>('/api/writes'); }
  undoWrite(id: string) { return this.post<WriteResult>(`/api/writes/${id}/undo`); }
}

export function errorMessage(e: unknown): string {
  const err = e as { error?: { error?: string; title?: string } | string; message?: string; status?: number };
  if (typeof err?.error === 'string' && err.error) return t(err.error);
  if (err?.error && typeof err.error === 'object') return t(err.error.error ?? err.error.title ?? 'Something went wrong.');
  if (err?.status === 0) return t('Cannot reach the server.');
  return t(err?.message ?? 'Something went wrong.');
}
