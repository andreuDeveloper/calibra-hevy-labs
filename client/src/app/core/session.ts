import { Injectable, computed, inject, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { Api } from './api';
import { Me } from './models';

/** Who is signed in, sync status, and a version counter that pages watch to reload after changes. */
@Injectable({ providedIn: 'root' })
export class Session {
  private api = inject(Api);
  readonly me = signal<Me | null>(null);
  readonly authenticated = computed(() => this.me()?.authenticated === true);
  /** Bumped after any change (assignments, profiles, writes) so pages reload their data. */
  readonly version = signal(0);
  private poll?: ReturnType<typeof setTimeout>;

  async load(): Promise<Me> {
    const me = await this.api.me();
    const wasSyncing = this.me()?.syncing;
    this.me.set(me);
    if (wasSyncing && !me.syncing) this.changed();
    clearTimeout(this.poll);
    if (me.syncing) this.poll = setTimeout(() => this.load(), 2500);
    return me;
  }

  changed() {
    this.version.update(v => v + 1);
  }

  async sync() {
    await this.api.sync();
    await this.load();
  }
}

export const authGuard: CanActivateFn = async () => {
  const session = inject(Session);
  const router = inject(Router);
  const me = session.me() ?? (await session.load().catch(() => null));
  return me?.authenticated ? true : router.parseUrl('/welcome');
};

export const guestGuard: CanActivateFn = async () => {
  const session = inject(Session);
  const router = inject(Router);
  const me = session.me() ?? (await session.load().catch(() => null));
  return me?.authenticated ? router.parseUrl('/') : true;
};
