import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnDestroy,
  ViewChild,
  computed,
  effect,
  input,
  output,
  signal
} from '@angular/core';
import * as L from 'leaflet';
import { ButtonModule } from 'primeng/button';
import { INDIA_DEFAULT_COORDINATES } from '../../core/models/auth.models';
import { LiveListingDto } from '../../core/models/listing.models';
import { CountdownTimerComponent } from '../../shared/components/countdown-timer/countdown-timer.component';
import { parseUtc } from '../../shared/utils/date.util';

type PinTone = 'safe' | 'warning' | 'critical' | 'ngo';

const PIN_COLOURS: Record<PinTone, { fill: string; stroke: string }> = {
  safe: { fill: '#059669', stroke: '#047857' },
  warning: { fill: '#d97706', stroke: '#b45309' },
  critical: { fill: '#dc2626', stroke: '#b91c1c' },
  ngo: { fill: '#4f46e5', stroke: '#4338ca' }
};

const MINUTE_MS = 60_000;

/**
 * Read-only Leaflet/OSM map of the live surplus feed. The NGO's own location renders as an
 * indigo pin; batch pins are emerald / amber / red by remaining safe time. Clicking a pin
 * opens a bottom detail card with a direct claim action.
 */
@Component({
  selector: 'app-ngo-live-map',
  standalone: true,
  imports: [ButtonModule, CountdownTimerComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './ngo-live-map.component.html',
  styleUrl: './ngo-live-map.component.css'
})
export class NgoLiveMapComponent implements AfterViewInit, OnDestroy {
  readonly listings = input.required<LiveListingDto[]>();
  readonly originLatitude = input.required<number>();
  readonly originLongitude = input.required<number>();
  readonly claim = output<LiveListingDto>();

  @ViewChild('mapHost', { static: true })
  private mapHost!: ElementRef<HTMLDivElement>;

  protected readonly selectedId = signal<string | null>(null);
  protected readonly selected = computed(
    () => this.listings().find((listing) => listing.id === this.selectedId()) ?? null
  );

  private map: L.Map | null = null;
  private markerLayer: L.LayerGroup | null = null;
  private ngoMarker: L.Marker | null = null;
  private resizeObserver: ResizeObserver | null = null;
  private lastSignature = '';

  constructor() {
    effect(() => {
      const listings = this.listings();
      const latitude = this.originLatitude();
      const longitude = this.originLongitude();

      if (!this.map) {
        return;
      }

      this.ngoMarker?.setLatLng([latitude, longitude]);
      this.renderMarkers(listings, latitude, longitude);
    });
  }

  ngAfterViewInit(): void {
    this.initMap();

    if (typeof ResizeObserver !== 'undefined') {
      this.resizeObserver = new ResizeObserver(() => this.map?.invalidateSize());
      this.resizeObserver.observe(this.mapHost.nativeElement);
    }

    // Tiles can size themselves before the tab panel finishes layout.
    window.setTimeout(() => this.map?.invalidateSize(), 120);
  }

  ngOnDestroy(): void {
    this.resizeObserver?.disconnect();
    this.resizeObserver = null;
    this.map?.remove();
    this.map = null;
    this.markerLayer = null;
    this.ngoMarker = null;
  }

  protected closeDetail(): void {
    this.selectedId.set(null);
  }

  protected claimSelected(listing: LiveListingDto): void {
    this.claim.emit(listing);
  }

  protected pinTone(expiresAtUtc: string): PinTone {
    const remaining = parseUtc(expiresAtUtc).getTime() - Date.now();

    if (!Number.isFinite(remaining) || remaining <= 0) {
      return 'critical';
    }
    if (remaining < 30 * MINUTE_MS) {
      return 'critical';
    }
    if (remaining <= 120 * MINUTE_MS) {
      return 'warning';
    }
    return 'safe';
  }

  protected distanceLabel(listing: LiveListingDto): string {
    return listing.distanceKm === null
      ? 'Distance unavailable'
      : `${listing.distanceKm.toFixed(1)} km away`;
  }

  private initMap(): void {
    const host = this.mapHost.nativeElement;
    const origin: L.LatLngExpression = [
      this.originLatitude(),
      this.originLongitude()
    ];

    this.map = L.map(host, {
      center: origin,
      zoom: this.initialZoom(this.originLatitude(), this.originLongitude()),
      zoomControl: true
    });

    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '&copy; OpenStreetMap contributors'
    }).addTo(this.map);

    this.markerLayer = L.layerGroup().addTo(this.map);

    this.ngoMarker = L.marker(origin, {
      icon: this.pinIcon('ngo'),
      title: 'Your NGO location',
      zIndexOffset: 500
    })
      .bindTooltip('Your NGO location', { direction: 'top', offset: [0, -38] })
      .addTo(this.map);

    this.renderMarkers(this.listings(), this.originLatitude(), this.originLongitude());
  }

  private renderMarkers(
    listings: LiveListingDto[],
    originLatitude: number,
    originLongitude: number
  ): void {
    const map = this.map;
    const layer = this.markerLayer;

    if (!map || !layer) {
      return;
    }

    layer.clearLayers();

    for (const listing of listings) {
      const marker = L.marker([listing.latitude, listing.longitude], {
        icon: this.pinIcon(this.pinTone(listing.expiresAtUtc)),
        title: listing.title
      });

      marker.on('click', () => this.selectedId.set(listing.id));
      layer.addLayer(marker);
    }

    const signature = [...listings.map((listing) => listing.id)].sort().join('|');

    if (signature === this.lastSignature) {
      return;
    }

    this.lastSignature = signature;

    if (listings.length === 0) {
      map.setView(
        [originLatitude, originLongitude],
        this.initialZoom(originLatitude, originLongitude)
      );
      return;
    }

    const bounds = L.latLngBounds(
      listings.map((listing) => [listing.latitude, listing.longitude] as [number, number])
    );
    bounds.extend([originLatitude, originLongitude]);
    map.fitBounds(bounds.pad(0.25), { maxZoom: 14 });
  }

  /** Country-level zoom when the origin is the Pan-India fallback, city zoom otherwise. */
  private initialZoom(latitude: number, longitude: number): number {
    return Math.abs(latitude - INDIA_DEFAULT_COORDINATES.latitude) < 0.01 &&
      Math.abs(longitude - INDIA_DEFAULT_COORDINATES.longitude) < 0.01
      ? 5
      : 12;
  }

  private pinIcon(tone: PinTone): L.DivIcon {
    const colour = PIN_COLOURS[tone];
    const label = tone === 'ngo' ? 'Your NGO' : 'Surplus batch';

    const svg = `
      <svg xmlns="http://www.w3.org/2000/svg" width="34" height="46" viewBox="0 0 34 46" fill="none" role="img" aria-label="${label}">
        <path d="M17 44.5S30.5 27.3 30.5 17.5A13.5 13.5 0 1 0 3.5 17.5c0 9.8 13.5 27 13.5 27Z"
              fill="${colour.fill}" stroke="${colour.stroke}" stroke-width="1.6"/>
        <circle cx="17" cy="17.4" r="5.4" fill="#ffffff" fill-opacity="0.92"/>
      </svg>`;

    return L.divIcon({
      className: 'ngo-map__pin',
      html: svg,
      iconSize: [34, 46],
      iconAnchor: [17, 44]
    });
  }
}
