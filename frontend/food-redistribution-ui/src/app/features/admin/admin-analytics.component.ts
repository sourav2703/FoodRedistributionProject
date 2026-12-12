import {
  ChangeDetectionStrategy,
  Component,
  OnDestroy,
  computed,
  inject,
  input,
  viewChild
} from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { Router } from '@angular/router';
import {
  ArcElement,
  BarController,
  BarElement,
  CategoryScale,
  Chart,
  ChartData,
  ChartOptions,
  DoughnutController,
  Legend,
  LinearScale,
  Tooltip
} from 'chart.js';
import { ChartModule, UIChart } from 'primeng/chart';
import { AdminAnalyticsDto } from '../../core/models/admin.models';
import {
  FOOD_CATEGORY_LABELS,
  LISTING_STATUS_LABELS,
  ListingStatus
} from '../../core/models/listing.models';

// Register exactly the controllers/elements the two charts need, once per module load.
Chart.register(
  ArcElement,
  BarController,
  BarElement,
  CategoryScale,
  DoughnutController,
  Legend,
  LinearScale,
  Tooltip
);

const STATUS_ORDER: ListingStatus[] = [
  'Available',
  'PartiallyReserved',
  'Reserved',
  'Completed',
  'Expired'
];

const STATUS_COLORS = ['#10b981', '#f59e0b', '#3b82f6', '#64748b', '#dc2626'];

/** Waste-mitigation KPI tiles plus Chart.js bar/doughnut views of the admin analytics snapshot. */
@Component({
  selector: 'app-admin-analytics',
  standalone: true,
  imports: [DecimalPipe, ChartModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './admin-analytics.component.html',
  styleUrl: './admin-analytics.component.css'
})
export class AdminAnalyticsComponent implements OnDestroy {
  readonly analytics = input<AdminAnalyticsDto | null>(null);
  readonly loading = input(false);
  readonly error = input<string | null>(null);

  private readonly router = inject(Router);
  private readonly categoryChart = viewChild<UIChart>('categoryChart');
  private readonly statusChart = viewChild<UIChart>('statusChart');

  protected readonly barData = computed<ChartData<'bar'>>(() => {
    const categories = this.analytics()?.byCategory ?? [];

    return {
      labels: categories.map((entry) => FOOD_CATEGORY_LABELS[entry.category]),
      datasets: [
        {
          label: 'Servings posted',
          data: categories.map((entry) => entry.servingsPosted),
          backgroundColor: '#94a3b8',
          borderRadius: 5,
          maxBarThickness: 34
        },
        {
          label: 'Servings rescued',
          data: categories.map((entry) => entry.servingsRescued),
          backgroundColor: '#059669',
          borderRadius: 5,
          maxBarThickness: 34
        },
        {
          label: 'Servings expired',
          data: categories.map((entry) => entry.servingsExpired),
          backgroundColor: '#dc2626',
          borderRadius: 5,
          maxBarThickness: 34
        }
      ]
    };
  });

  protected readonly barOptions = computed<ChartOptions<'bar'>>(() => ({
    responsive: true,
    maintainAspectRatio: false,
    animation: { duration: 550, easing: 'easeOutQuart' },
    interaction: { mode: 'index', intersect: false },
    plugins: {
      legend: {
        position: 'bottom',
        labels: { usePointStyle: true, boxWidth: 8, padding: 16 }
      },
      tooltip: {
        callbacks: {
          label: (context) => `${context.dataset.label ?? 'Servings'}: ${context.parsed.y}`
        }
      }
    },
    scales: {
      x: {
        grid: { display: false },
        ticks: { color: '#64748b', maxRotation: 0, autoSkip: false }
      },
      y: {
        beginAtZero: true,
        ticks: { precision: 0, color: '#64748b' },
        grid: { color: 'rgba(148, 163, 184, 0.25)' }
      }
    }
  }));

  protected readonly doughnutData = computed<ChartData<'doughnut'>>(() => {
    const breakdown = this.analytics()?.byListingStatus ?? [];
    const counts = STATUS_ORDER.map(
      (status) => breakdown.find((entry) => entry.status === status)?.count ?? 0
    );

    return {
      labels: STATUS_ORDER.map((status) => LISTING_STATUS_LABELS[status]),
      datasets: [
        {
          label: 'Listings',
          data: counts,
          backgroundColor: STATUS_COLORS,
          borderColor: '#ffffff',
          borderWidth: 2,
          hoverOffset: 6
        }
      ]
    };
  });

  protected readonly doughnutOptions = computed<ChartOptions<'doughnut'>>(() => ({
    responsive: true,
    maintainAspectRatio: false,
    cutout: '62%',
    animation: { duration: 550, easing: 'easeOutQuart' },
    plugins: {
      legend: {
        position: 'bottom',
        labels: { usePointStyle: true, boxWidth: 8, padding: 14 }
      }
    }
  }));

  ngOnDestroy(): void {
    this.destroyChart(this.categoryChart());
    this.destroyChart(this.statusChart());
  }

  /** KPI navigation: the admin shell remounts on the matching route. */
  protected goToListings(): void {
    void this.router.navigate(['/admin/listings']);
  }

  protected goToAccounts(
    status?: 'Pending' | 'Approved',
    role?: 'FoodDonor' | 'VerifiedNGO',
    isActive?: boolean
  ): void {
    void this.router.navigate(['/admin/accounts'], {
      queryParams: {
        status,
        role,
        active: isActive === undefined ? undefined : String(isActive)
      }
    });
  }

  protected goToQualityAudit(): void {
    void this.router.navigate(['/admin/audit-logs'], {
      queryParams: { action: 'QualityAlert' }
    });
  }

  protected clampRate(rate: number): number {
    return Math.max(0, Math.min(100, Number.isFinite(rate) ? rate : 0));
  }

  protected statusSummary(): string {
    const breakdown = this.analytics()?.byListingStatus ?? [];

    return STATUS_ORDER.map((status) => {
      const count = breakdown.find((entry) => entry.status === status)?.count ?? 0;
      return `${LISTING_STATUS_LABELS[status]}: ${count}`;
    }).join(' · ');
  }

  private destroyChart(chart: UIChart | undefined): void {
    if (chart?.chart) {
      chart.chart.destroy();
      chart.chart = null;
    }
  }
}
