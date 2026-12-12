import {
  ChangeDetectionStrategy,
  Component,
  OnDestroy,
  OnInit,
  computed,
  effect,
  input,
  output,
  signal
} from '@angular/core';
import { parseUtc } from '../../utils/date.util';

type CountdownUrgency = 'safe' | 'warning' | 'critical' | 'expired';

const MINUTE_MS = 60_000;

/**
 * Live UTC countdown for a listing's expiry. Ticks once per second, colours itself by
 * remaining time (> 90 min emerald, 30–90 min amber, < 30 min red + urgency glow) and emits
 * `expired` exactly once when the deadline passes.
 */
@Component({
  selector: 'app-countdown-timer',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './countdown-timer.component.html',
  styleUrl: './countdown-timer.component.css'
})
export class CountdownTimerComponent implements OnInit, OnDestroy {
  readonly expiresAtUtc = input.required<string>();
  readonly expired = output<void>();

  private readonly now = signal(Date.now());
  private timer: ReturnType<typeof setInterval> | null = null;
  private expiredEmitted = false;

  readonly remainingMs = computed(() => {
    // Defensive: API payloads always end in Z, but a missing timezone is treated as UTC so a
    // DB timestamp can never appear already expired in IST.
    const expiresAt = parseUtc(this.expiresAtUtc()).getTime();
    return Number.isNaN(expiresAt) ? 0 : Math.max(0, expiresAt - this.now());
  });

  readonly urgency = computed<CountdownUrgency>(() => {
    const remaining = this.remainingMs();

    if (remaining <= 0) {
      return 'expired';
    }
    if (remaining < 30 * MINUTE_MS) {
      return 'critical';
    }
    if (remaining <= 90 * MINUTE_MS) {
      return 'warning';
    }
    return 'safe';
  });

  readonly label = computed(() => {
    const remaining = this.remainingMs();

    if (remaining <= 0) {
      return 'Expired';
    }

    const totalSeconds = Math.floor(remaining / 1000);
    const hours = Math.floor(totalSeconds / 3600);
    const minutes = Math.floor((totalSeconds % 3600) / 60);
    const seconds = totalSeconds % 60;

    return `${this.pad(hours)}:${this.pad(minutes)}:${this.pad(seconds)}`;
  });

  readonly icon = computed(() => {
    switch (this.urgency()) {
      case 'expired':
        return 'pi pi-ban';
      case 'critical':
        return 'pi pi-exclamation-circle';
      default:
        return 'pi pi-clock';
    }
  });

  constructor() {
    // A new deadline (e.g. after a refresh) re-arms the one-shot expired emission.
    effect(() => {
      this.expiresAtUtc();
      this.expiredEmitted = false;
    });
  }

  ngOnInit(): void {
    this.now.set(Date.now());
    this.timer = setInterval(() => this.tick(), 1000);
  }

  ngOnDestroy(): void {
    if (this.timer) {
      clearInterval(this.timer);
      this.timer = null;
    }
  }

  private tick(): void {
    this.now.set(Date.now());

    if (!this.expiredEmitted && this.remainingMs() <= 0) {
      this.expiredEmitted = true;
      this.expired.emit();
    }
  }

  private pad(value: number): string {
    return value.toString().padStart(2, '0');
  }
}
