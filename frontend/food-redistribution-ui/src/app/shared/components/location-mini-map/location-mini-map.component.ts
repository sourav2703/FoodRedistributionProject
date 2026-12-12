import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnDestroy,
  ViewChild,
  effect,
  input
} from '@angular/core';
import * as L from 'leaflet';

/**
 * Small interactive Leaflet/OpenStreetMap view with a single pin. Used by the shared batch
 * detail drawer and the My Profile page so both show the exact saved location.
 */
@Component({
  selector: 'app-location-mini-map',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div
      #mapHost
      class="mini-map__canvas"
      role="application"
      [style.--mini-map-height]="height() + 'px'"
      [attr.aria-label]="label()"
    ></div>
  `,
  styles: [
    `
      :host {
        display: block;
        min-width: 0;
      }

      .mini-map__canvas {
        width: 100%;
        height: var(--mini-map-height, 210px);
        border: 1px solid var(--color-border);
        border-radius: var(--radius-md);
        background: #e2e8f0;
        overflow: hidden;
      }

      :host ::ng-deep .leaflet-container {
        font: inherit;
        background: #e2e8f0;
      }

      :host ::ng-deep .leaflet-control-attribution {
        font-size: 0.6rem;
      }
    `
  ]
})
export class LocationMiniMapComponent implements AfterViewInit, OnDestroy {
  readonly latitude = input.required<number>();
  readonly longitude = input.required<number>();
  readonly label = input('Pickup location');
  readonly zoom = input(15);
  readonly height = input(210);

  @ViewChild('mapHost', { static: true })
  private mapHost!: ElementRef<HTMLDivElement>;

  private map: L.Map | null = null;
  private marker: L.Marker | null = null;
  private resizeObserver: ResizeObserver | null = null;

  constructor() {
    effect(() => {
      const latitude = this.latitude();
      const longitude = this.longitude();

      if (!this.map || !this.valid(latitude, longitude)) {
        return;
      }

      this.marker?.setLatLng([latitude, longitude]);
      this.map.setView([latitude, longitude], this.zoom(), { animate: false });
    });
  }

  ngAfterViewInit(): void {
    const latitude = this.latitude();
    const longitude = this.longitude();

    if (!this.valid(latitude, longitude)) {
      return;
    }

    this.map = L.map(this.mapHost.nativeElement, {
      center: [latitude, longitude],
      zoom: this.zoom(),
      scrollWheelZoom: false
    });

    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '&copy; OpenStreetMap contributors'
    }).addTo(this.map);

    this.marker = L.marker([latitude, longitude], {
      title: this.label()
    })
      .bindTooltip(this.label(), { direction: 'top', offset: [0, -32] })
      .addTo(this.map);

    if (typeof ResizeObserver !== 'undefined') {
      this.resizeObserver = new ResizeObserver(() => this.map?.invalidateSize());
      this.resizeObserver.observe(this.mapHost.nativeElement);
    }

    // PrimeNG drawers animate in, so size the map once immediately and again after the
    // slide-over has settled.
    window.setTimeout(() => this.map?.invalidateSize(), 140);
    window.setTimeout(() => this.map?.invalidateSize(), 420);
  }

  ngOnDestroy(): void {
    this.resizeObserver?.disconnect();
    this.resizeObserver = null;
    this.map?.remove();
    this.map = null;
    this.marker = null;
  }

  private valid(latitude: number, longitude: number): boolean {
    return (
      Number.isFinite(latitude) &&
      Number.isFinite(longitude) &&
      Math.abs(latitude) <= 90 &&
      Math.abs(longitude) <= 180
    );
  }
}
