import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { AuthService } from '../auth/auth.service';
import { SignalRService } from './signalr.service';

export type NotificationKind =
  | 'new-listing'
  | 'listing-updated'
  | 'listing-expired'
  | 'quality-alert'
  | 'local';

export interface AppNotification {
  id: string;
  kind: NotificationKind;
  title: string;
  message: string;
  route: string;
  createdAtUtc: string;
  read: boolean;
}

const MAX_ITEMS = 25;
const STORAGE_PREFIX = 'fr.notifications.';

/**
 * Per-user, localStorage-backed notification feed. It listens to the hub's operational events
 * and also accepts local action messages, keeping at most 25 newest alerts.
 */
@Injectable({ providedIn: 'root' })
export class NotificationService {
  private readonly auth = inject(AuthService);
  private readonly signalR = inject(SignalRService);

  private readonly _items = signal<AppNotification[]>([]);
  readonly items = this._items.asReadonly();
  readonly unreadCount = computed(() => this._items().filter((item) => !item.read).length);

  private activeUserId: string | null = null;

  constructor() {
    effect(
      () => {
        const userId = this.auth.currentUser()?.id ?? null;
        this.setUser(userId);
      },
      { allowSignalWrites: true }
    );

    this.signalR.newListing$.subscribe((event) => {
      this.push({
        kind: 'new-listing',
        title: 'New surplus batch',
        message: `${event.title} · ${event.remainingServings} servings available`,
        route: this.dashboardRoute()
      });
    });

    this.signalR.listingUpdated$.subscribe((event) => {
      this.push({
        kind: 'listing-updated',
        title: 'Batch updated',
        message: `${event.remainingServings} servings remain · expiry refreshed`,
        route: this.dashboardRoute()
      });
    });

    this.signalR.listingExpired$.subscribe((event) => {
      this.push({
        kind: 'listing-expired',
        title: 'Batch expired',
        message: 'A live batch passed its safe pickup window and closed.',
        route: this.dashboardRoute()
      });
    });

    this.signalR.qualityAlert$.subscribe((event) => {
      this.push({
        kind: 'quality-alert',
        title: 'Quality alert',
        message: event.qualityRemarks ?? 'A stale-food rejection was logged.',
        route: this.auth.userRole() === 'Admin' ? '/admin/audit-logs' : '/profile'
      });
    });
  }

  /** Adds a notification for an action performed locally in the UI. */
  addLocal(title: string, message: string, route: string): void {
    this.push({ kind: 'local', title, message, route });
  }

  markRead(id: string): void {
    this.update((items) =>
      items.map((item) => (item.id === id ? { ...item, read: true } : item))
    );
  }

  markAllRead(): void {
    this.update((items) => items.map((item) => ({ ...item, read: true })));
  }

  clear(): void {
    if (!this.activeUserId) {
      return;
    }

    this._items.set([]);
    this.remove(this.storageKey(this.activeUserId));
  }

  private setUser(userId: string | null): void {
    if (userId === this.activeUserId) {
      return;
    }

    this.activeUserId = userId;
    this._items.set(userId ? this.read(userId) : []);
  }

  private push(entry: Omit<AppNotification, 'id' | 'createdAtUtc' | 'read'>): void {
    if (!this.activeUserId) {
      return;
    }

    const item: AppNotification = {
      ...entry,
      id: `${Date.now()}-${Math.random().toString(36).slice(2, 8)}`,
      createdAtUtc: new Date().toISOString(),
      read: false
    };

    this.update((items) => [item, ...items].slice(0, MAX_ITEMS));
  }

  private update(change: (items: AppNotification[]) => AppNotification[]): void {
    if (!this.activeUserId) {
      return;
    }

    const next = change(this._items());
    this._items.set(next);
    this.write(this.storageKey(this.activeUserId), next);
  }

  private read(userId: string): AppNotification[] {
    try {
      const raw = localStorage.getItem(this.storageKey(userId));

      if (!raw) {
        return [];
      }

      const parsed = JSON.parse(raw) as unknown;

      return Array.isArray(parsed)
        ? (parsed as AppNotification[]).filter(
            (item) =>
              item &&
              typeof item.id === 'string' &&
              typeof item.title === 'string' &&
              typeof item.message === 'string' &&
              typeof item.createdAtUtc === 'string'
          )
        : [];
    } catch {
      return [];
    }
  }

  private write(key: string, items: AppNotification[]): void {
    try {
      localStorage.setItem(key, JSON.stringify(items));
    } catch {
      /* storage may be unavailable in private mode */
    }
  }

  private remove(key: string): void {
    try {
      localStorage.removeItem(key);
    } catch {
      /* ignore */
    }
  }

  private storageKey(userId: string): string {
    return `${STORAGE_PREFIX}${userId}`;
  }

  private dashboardRoute(): string {
    switch (this.auth.userRole()) {
      case 'FoodDonor':
        return '/donor/batches';
      case 'VerifiedNGO':
        return '/ngo/live';
      case 'Admin':
        return '/admin/analytics';
      default:
        return '/';
    }
  }
}
