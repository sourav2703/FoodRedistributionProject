import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  signal
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MessageService } from 'primeng/api';
import { Router } from '@angular/router';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import { ProgressBarModule } from 'primeng/progressbar';
import { SelectModule } from 'primeng/select';
import { problemMessage } from '../../core/http/problem-details.util';
import { AdminListingDto } from '../../core/models/admin.models';
import {
  FOOD_CATEGORY_OPTIONS,
  FoodCategory,
  ListingStatus
} from '../../core/models/listing.models';
import { AdminService } from '../../core/services/admin.service';
import { CountdownTimerComponent } from '../../shared/components/countdown-timer/countdown-timer.component';
import { StatusBadgeComponent } from '../../shared/components/status-badge/status-badge.component';
import { hygieneOutOfFive, hygieneTone } from '../../shared/utils/hygiene.util';

type StatusFilter = 'all' | 'active' | ListingStatus;

interface StatusChip {
  label: string;
  value: StatusFilter;
}

const STATUS_CHIPS: StatusChip[] = [
  { label: 'All', value: 'all' },
  { label: 'Active', value: 'active' },
  { label: 'Available', value: 'Available' },
  { label: 'Partially reserved', value: 'PartiallyReserved' },
  { label: 'Fully reserved', value: 'Reserved' },
  { label: 'Completed', value: 'Completed' },
  { label: 'Expired', value: 'Expired' }
];

const ACTIVE_STATUSES: ListingStatus[] = ['Available', 'PartiallyReserved', 'Reserved'];

/** Admin "All Listings" directory: instant search, status/category filters and detail page links. */
@Component({
  selector: 'app-admin-listings',
  standalone: true,
  imports: [
    FormsModule,
    ButtonModule,
    InputTextModule,
    ProgressBarModule,
    SelectModule,
    CountdownTimerComponent,
    StatusBadgeComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './admin-listings.component.html',
  styleUrl: './admin-listings.component.css'
})
export class AdminListingsComponent {
  readonly refreshTick = input(0);

  private readonly admin = inject(AdminService);
  private readonly messages = inject(MessageService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly listings = signal<AdminListingDto[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal<string | null>(null);
  protected readonly searchTerm = signal('');
  protected readonly statusFilter = signal<StatusFilter>('all');
  protected readonly categoryFilter = signal<FoodCategory | 'all'>('all');

  protected readonly statusChips = STATUS_CHIPS;

  protected readonly categoryOptions: { label: string; value: FoodCategory | 'all' }[] = [
    { label: 'All categories', value: 'all' },
    ...FOOD_CATEGORY_OPTIONS.map((option) => ({
      label: option.label,
      value: option.value as FoodCategory | 'all'
    }))
  ];

  protected readonly filteredListings = computed(() => {
    const term = this.searchTerm().trim().toLowerCase();
    const status = this.statusFilter();
    const category = this.categoryFilter();

    return this.listings().filter((listing) => {
      const matchesStatus =
        status === 'all' ||
        (status === 'active' && ACTIVE_STATUSES.includes(listing.status)) ||
        listing.status === status;

      if (!matchesStatus) {
        return false;
      }

      if (category !== 'all' && listing.foodCategory !== category) {
        return false;
      }

      if (!term) {
        return true;
      }

      return (
        listing.title.toLowerCase().includes(term) ||
        listing.donorName.toLowerCase().includes(term) ||
        listing.pickupAddress.toLowerCase().includes(term)
      );
    });
  });

  private requestId = 0;
  private lastTick = 0;

  constructor() {
    this.loadListings();

    effect(
      () => {
        const tick = this.refreshTick();
        if (tick !== this.lastTick) {
          this.lastTick = tick;
          this.loadListings();
        }
      },
      { allowSignalWrites: true }
    );
  }

  protected loadListings(): void {
    this.loading.set(true);
    this.error.set(null);

    const requestId = ++this.requestId;

    this.admin
      .getListings()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (listings) => {
          if (requestId !== this.requestId) {
            return;
          }
          this.listings.set(listings);
          this.loading.set(false);
        },
        error: (error: unknown) => {
          if (requestId !== this.requestId) {
            return;
          }
          const message = problemMessage(error, 'The listing directory could not be loaded.');
          this.error.set(message);
          this.loading.set(false);
          this.messages.add({
            severity: 'error',
            summary: 'Listings unavailable',
            detail: message,
            life: 6000
          });
        }
      });
  }

  protected setStatusFilter(value: StatusFilter): void {
    this.statusFilter.set(value);
  }

  protected onCategoryChange(value: FoodCategory | 'all'): void {
    this.categoryFilter.set(value);
  }

  protected resetFilters(): void {
    this.searchTerm.set('');
    this.statusFilter.set('all');
    this.categoryFilter.set('all');
  }

  protected openDetail(listing: AdminListingDto): void {
    void this.router.navigate(['/listings', listing.id]);
  }

  protected remainingPercent(listing: AdminListingDto): number {
    if (listing.totalServings <= 0) {
      return 0;
    }
    return Math.round((listing.remainingServings / listing.totalServings) * 100);
  }

  protected hygieneFive(score: number): string {
    return hygieneOutOfFive(score);
  }

  protected hygieneTone(score: number): string {
    return hygieneTone(score);
  }
}
