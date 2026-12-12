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
import { ButtonModule } from 'primeng/button';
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
  imports: [DecimalPipe, ChartModule, ButtonModule],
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
          maxBarThickness: 28,
          categoryPercentage: 0.72,
          barPercentage: 0.86
        },
        {
          label: 'Servings rescued',
          data: categories.map((entry) => entry.servingsRescued),
          backgroundColor: '#059669',
          borderRadius: 5,
          maxBarThickness: 28,
          categoryPercentage: 0.72,
          barPercentage: 0.86
        },
        {
          label: 'Servings expired',
          data: categories.map((entry) => entry.servingsExpired),
          backgroundColor: '#dc2626',
          borderRadius: 5,
          maxBarThickness: 28,
          categoryPercentage: 0.72,
          barPercentage: 0.86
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
        display: true,
        position: 'bottom',
        labels: {
          usePointStyle: true,
          boxWidth: 9,
          padding: 16,
          color: '#334155',
          font: { size: 11, weight: 600 }
        }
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
        ticks: { color: '#475569', maxRotation: 0, autoSkip: false, font: { size: 11 } }
      },
      y: {
        beginAtZero: true,
        ticks: { precision: 0, color: '#64748b', maxTicksLimit: 6 },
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
        display: true,
        position: 'bottom',
        labels: {
          usePointStyle: true,
          boxWidth: 9,
          padding: 14,
          color: '#334155',
          font: { size: 11, weight: 600 }
        }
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

  /** Client-side CSV of the KPI snapshot plus the per-category servings split. */
  protected exportCsv(): void {
    const data = this.analytics();

    if (!data) {
      return;
    }

    const rows: string[][] = [
      ['Food Rescue Kolkata - waste mitigation analytics'],
      ['Generated at (UTC)', new Date().toISOString()],
      [],
      ['Metric', 'Value'],
      ['Total listings', String(data.totalListings)],
      ['Active listings', String(data.activeListings)],
      ['Servings posted', String(data.totalServingsPosted)],
      ['Servings rescued', String(data.totalServingsRescued)],
      ['Servings expired', String(data.totalServingsExpired)],
      ['Waste mitigation rate (%)', String(this.clampRate(data.wasteMitigationRatePercent))],
      ['Stale quality alerts', String(data.staleQualityFlagsCount)],
      ['Approved donors', String(data.approvedDonors)],
      ['Approved NGOs', String(data.approvedNgos)],
      ['Pending KYC approvals', String(data.pendingKycCount)],
      ['Deactivated accounts', String(data.deactivatedAccountsCount)],
      [],
      ['Food category', 'Servings posted', 'Servings rescued', 'Servings expired'],
      ...data.byCategory.map((entry) => [
        FOOD_CATEGORY_LABELS[entry.category],
        String(entry.servingsPosted),
        String(entry.servingsRescued),
        String(entry.servingsExpired)
      ])
    ];

    const csv = rows
      .map((row) => row.map((value) => this.csvCell(value)).join(','))
      .join('\r\n');

    const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const anchor = document.createElement('a');
    anchor.href = url;
    anchor.download = 'food-rescue-analytics.csv';
    document.body.appendChild(anchor);
    anchor.click();
    anchor.remove();
    window.setTimeout(() => URL.revokeObjectURL(url), 1000);
  }

  private csvCell(value: string): string {
    return /[",\r\n]/.test(value) ? `"${value.replace(/"/g, '""')}"` : value;
  }

  private destroyChart(chart: UIChart | undefined): void {
    if (chart?.chart) {
      chart.chart.destroy();
      chart.chart = null;
    }
  }
}
