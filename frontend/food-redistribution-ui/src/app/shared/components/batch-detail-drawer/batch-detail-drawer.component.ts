import { ChangeDetectionStrategy, Component, computed, input, model } from '@angular/core';
import { ProgressBarModule } from 'primeng/progressbar';
import { DrawerModule } from 'primeng/drawer';
import { BatchDetail } from '../../../core/models/batch-detail.models';
import {
  FOOD_CATEGORY_LABELS,
  STORAGE_CONDITION_OPTIONS
} from '../../../core/models/listing.models';
import { CountdownTimerComponent } from '../countdown-timer/countdown-timer.component';
import { StatusBadgeComponent } from '../status-badge/status-badge.component';
import { LocationMiniMapComponent } from '../location-mini-map/location-mini-map.component';
import { formatIst } from '../../utils/date.util';
import {
  hygieneOutOfFive,
  hygieneTone
} from '../../utils/hygiene.util';

/**
 * Shared, responsive slide-over that renders the full batch/pickup context: description,
 * hygiene verification, split progress, reservation breakdown, exact pickup pin and the
 * role-specific actions projected by the owning feature.
 */
@Component({
  selector: 'app-batch-detail-drawer',
  standalone: true,
  imports: [
    DrawerModule,
    ProgressBarModule,
    CountdownTimerComponent,
    StatusBadgeComponent,
    LocationMiniMapComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './batch-detail-drawer.component.html',
  styleUrl: './batch-detail-drawer.component.css'
})
export class BatchDetailDrawerComponent {
  readonly visible = model.required<boolean>();
  readonly detail = input<BatchDetail | null>(null);

  protected readonly remainingPercent = computed(() => {
    const detail = this.detail();
    if (!detail || detail.totalServings <= 0) {
      return 0;
    }
    return Math.round((detail.remainingServings / detail.totalServings) * 100);
  });

  protected readonly reservedServings = computed(() => {
    const detail = this.detail();
    if (!detail) {
      return 0;
    }
    return Math.max(0, detail.totalServings - detail.remainingServings);
  });

  protected categoryLabel(category: BatchDetail['foodCategory']): string {
    return FOOD_CATEGORY_LABELS[category];
  }

  protected storageLabel(storage: BatchDetail['storageCondition']): string {
    return STORAGE_CONDITION_OPTIONS.find((option) => option.value === storage)?.label ?? storage;
  }

  protected hygieneFive(score: number | null): string {
    return hygieneOutOfFive(score);
  }

  protected hygieneTone(score: number | null): 'good' | 'fair' | 'poor' {
    return hygieneTone(score);
  }

  protected preparedAt(utc: string): string {
    return formatIst(utc);
  }

  protected distanceLabel(detail: BatchDetail): string {
    return detail.distanceKm === null || detail.distanceKm === undefined
      ? 'Distance unavailable'
      : `${detail.distanceKm.toFixed(1)} km away`;
  }

  protected mapsUrl(detail: BatchDetail): string {
    return `https://www.google.com/maps/search/?api=1&query=${detail.latitude},${detail.longitude}`;
  }
}
