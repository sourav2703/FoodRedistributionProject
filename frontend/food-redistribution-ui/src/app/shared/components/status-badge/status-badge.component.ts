import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { TagModule } from 'primeng/tag';
import {
  ListingStatus,
  ReservationStatus,
  StorageCondition
} from '../../../core/models/listing.models';

export type StatusBadgeKind = 'listing' | 'reservation' | 'storage';

type TagSeverity = 'success' | 'secondary' | 'info' | 'warn' | 'danger' | 'contrast';

interface BadgeSpec {
  label: string;
  severity: TagSeverity;
  icon: string;
}

const LISTING_BADGES: Record<ListingStatus, BadgeSpec> = {
  Available: { label: 'Available', severity: 'success', icon: 'pi pi-check-circle' },
  PartiallyReserved: {
    label: 'Partially reserved',
    severity: 'warn',
    icon: 'pi pi-chart-pie'
  },
  Reserved: { label: 'Fully reserved', severity: 'info', icon: 'pi pi-lock' },
  Completed: { label: 'Completed', severity: 'contrast', icon: 'pi pi-check-square' },
  Expired: { label: 'Expired', severity: 'danger', icon: 'pi pi-ban' }
};

const RESERVATION_BADGES: Record<ReservationStatus, BadgeSpec> = {
  Reserved: { label: 'Awaiting handover', severity: 'info', icon: 'pi pi-hourglass' },
  PickedUp: { label: 'Picked up', severity: 'success', icon: 'pi pi-check-circle' },
  Cancelled: { label: 'Cancelled', severity: 'secondary', icon: 'pi pi-times' },
  RejectedStale: {
    label: 'Rejected · stale',
    severity: 'danger',
    icon: 'pi pi-exclamation-triangle'
  }
};

const STORAGE_BADGES: Record<StorageCondition, BadgeSpec> = {
  HotPacked: { label: 'Hot packed', severity: 'warn', icon: 'pi pi-bolt' },
  Refrigerated: { label: 'Refrigerated', severity: 'info', icon: 'pi pi-box' },
  Ambient: { label: 'Ambient', severity: 'secondary', icon: 'pi pi-sun' }
};

/** Consistent PrimeNG tag for listing, reservation and storage status values. */
@Component({
  selector: 'app-status-badge',
  standalone: true,
  imports: [TagModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <p-tag
      [value]="spec().label"
      [severity]="spec().severity"
      [icon]="spec().icon"
      styleClass="status-badge"
    />
  `,
  styles: [
    `
      :host {
        display: inline-flex;
        max-width: 100%;
      }

      :host ::ng-deep .status-badge {
        white-space: nowrap;
      }
    `
  ]
})
export class StatusBadgeComponent {
  readonly kind = input.required<StatusBadgeKind>();
  readonly value = input.required<string>();

  readonly spec = computed<BadgeSpec>(() => {
    switch (this.kind()) {
      case 'listing':
        return LISTING_BADGES[this.value() as ListingStatus] ?? this.fallback();
      case 'reservation':
        return RESERVATION_BADGES[this.value() as ReservationStatus] ?? this.fallback();
      case 'storage':
        return STORAGE_BADGES[this.value() as StorageCondition] ?? this.fallback();
      default:
        return this.fallback();
    }
  });

  private fallback(): BadgeSpec {
    return { label: this.value(), severity: 'secondary', icon: 'pi pi-info-circle' };
  }
}
