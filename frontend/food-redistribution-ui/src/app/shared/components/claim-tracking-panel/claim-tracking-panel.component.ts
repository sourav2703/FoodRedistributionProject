import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  OnDestroy,
  OnInit,
  ViewChild,
  computed,
  effect,
  inject,
  input,
  output,
  signal
} from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MessageService } from 'primeng/api';
import { ButtonModule } from 'primeng/button';
import { InputTextModule } from 'primeng/inputtext';
import * as L from 'leaflet';
import { AuthService } from '../../../core/auth/auth.service';
import { assetUrl } from '../../../core/http/api-url.util';
import { problemMessage } from '../../../core/http/problem-details.util';
import {
  ClaimMessageDto,
  ClaimTrackingView,
  ReservationStatus
} from '../../../core/models/listing.models';
import { ClaimTrackingService } from '../../../core/services/claim-tracking.service';
import { SignalRService } from '../../../core/services/signalr.service';

type TrackingRole = 'donor' | 'ngo';

interface TimelineStep {
  label: string;
  at: string | null;
  done: boolean;
  active: boolean;
}

const QUICK_REPLIES: Record<TrackingRole, string[]> = {
  donor: [
    'I am at the pickup point.',
    'Please call me on arrival.',
    'Food is packed and ready.',
    'Running about 10 minutes late.'
  ],
  ngo: [
    'Volunteer is on the way.',
    'Arriving in about 10 minutes.',
    'Pickup complete — thank you!',
    'Please keep the food warm until arrival.'
  ]
};

/**
 * Shared Swiggy/Zomato-style claim tracker used by donor handovers, listing details and the
 * NGO claims page: 5-step timeline, volunteer controls, live GPS map, SignalR chat and proof.
 */
@Component({
  selector: 'app-claim-tracking-panel',
  standalone: true,
  imports: [FormsModule, DatePipe, DecimalPipe, ButtonModule, InputTextModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './claim-tracking-panel.component.html',
  styleUrl: './claim-tracking-panel.component.css'
})
export class ClaimTrackingPanelComponent implements OnInit, AfterViewInit, OnDestroy {
  readonly claim = input.required<ClaimTrackingView>();
  readonly role = input.required<TrackingRole>();
  readonly changed = output<void>();

  protected readonly auth = inject(AuthService);
  private readonly messages = inject(MessageService);
  private readonly claims = inject(ClaimTrackingService);
  protected readonly signalR = inject(SignalRService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly expanded = signal(true);
  protected readonly status = signal<ReservationStatus>('Reserved');
  protected readonly volunteerName = signal<string | null>(null);
  protected readonly volunteerPhone = signal<string | null>(null);
  protected readonly volunteerVehicleNo = signal<string | null>(null);
  protected readonly volunteerAssignedAtUtc = signal<string | null>(null);
  protected readonly onTheWayAtUtc = signal<string | null>(null);
  protected readonly pickedUpAtUtc = signal<string | null>(null);
  protected readonly proofPhotoUrl = signal<string | null>(null);
  protected readonly locationUpdatedAtUtc = signal<string | null>(null);

  protected readonly volunteerNameInput = signal('');
  protected readonly volunteerPhoneInput = signal('');
  protected readonly volunteerVehicleInput = signal('');

  protected readonly assigning = signal(false);
  protected readonly markingOnTheWay = signal(false);
  protected readonly uploadingProof = signal(false);
  protected readonly selectedProof = signal<File | null>(null);
  protected readonly proofPreview = signal<string | null>(null);

  protected readonly volunteerPosition = signal<{ latitude: number; longitude: number } | null>(
    null
  );
  protected readonly tracking = signal(false);
  protected readonly trackingBusy = signal(false);

  protected readonly chatOpen = signal(false);
  protected readonly chatMessages = signal<ClaimMessageDto[]>([]);
  protected readonly chatDraft = signal('');
  protected readonly sendingMessage = signal(false);
  protected readonly chatError = signal<string | null>(null);
  protected readonly unreadCount = signal(0);

  protected readonly quickReplies = computed(() => QUICK_REPLIES[this.role()]);

  protected readonly displayVolunteerName = computed(
    () => this.volunteerName() ?? this.claim().assignedVolunteerName ?? 'Volunteer'
  );

  protected readonly distanceKm = computed(() => {
    const position = this.volunteerPosition();
    const claim = this.claim();

    if (!position) {
      return null;
    }

    return this.haversine(
      position.latitude,
      position.longitude,
      claim.latitude,
      claim.longitude
    );
  });

  protected readonly etaMinutes = computed(() => {
    const distance = this.distanceKm();

    if (distance === null) {
      return null;
    }

    // Assumes city traffic at ~25 km/h.
    return Math.max(1, Math.round((distance / 25) * 60));
  });

  protected readonly steps = computed<TimelineStep[]>(() => {
    const claim = this.claim();
    const pickedAt = this.pickedUpAtUtc() ?? claim.completedAtUtc;
    const assigned = this.volunteerAssignedAtUtc();

    const raw = [
      { label: 'Posted', at: claim.claimedAtUtc, done: true },
      { label: 'Claimed', at: claim.claimedAtUtc, done: true },
      {
        label: 'Volunteer Assigned',
        at: assigned,
        done: !!assigned || !!this.volunteerName()
      },
      { label: 'On the Way', at: this.onTheWayAtUtc(), done: !!this.onTheWayAtUtc() },
      {
        label: 'Picked Up',
        at: pickedAt,
        done: this.status() === 'PickedUp' || !!this.pickedUpAtUtc()
      }
    ];

    const firstPending = raw.findIndex((step) => !step.done);

    return raw.map((step, index) => ({
      ...step,
      active: firstPending === -1 ? index === raw.length - 1 : index === firstPending
    }));
  });

  @ViewChild('trackingMapHost') private mapHost?: ElementRef<HTMLDivElement>;
  @ViewChild('chatScroll') private chatScroll?: ElementRef<HTMLDivElement>;

  private map: L.Map | null = null;
  private volunteerMarker: L.Marker | null = null;
  private pickupMarker: L.Marker | null = null;
  private watchId: number | null = null;
  private lastLocationSentAt = 0;
  private chatLoaded = false;

  constructor() {
    effect(
      () => {
        const claim = this.claim();
        this.applyClaim(claim);
      },
      { allowSignalWrites: true }
    );
  }

  ngOnInit(): void {
    const claimId = this.claim().id;

    void this.signalR.joinClaimGroup(claimId);
    this.loadChat(claimId);

    this.signalR.claimStatusUpdated$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((event) => {
        if (event.claimId !== this.claim().id) {
          return;
        }

        const wasPickedUp = this.status() === 'PickedUp';

        this.status.set(event.status);
        this.volunteerName.set(event.volunteerName);
        this.volunteerPhone.set(event.volunteerPhone);
        this.volunteerVehicleNo.set(event.volunteerVehicleNo);
        this.volunteerAssignedAtUtc.set(event.volunteerAssignedAtUtc);
        this.onTheWayAtUtc.set(event.onTheWayAtUtc);
        this.pickedUpAtUtc.set(event.pickedUpAtUtc);
        this.proofPhotoUrl.set(event.pickupProofPhotoUrl);

        if (!wasPickedUp && event.status === 'PickedUp') {
          this.changed.emit();
        }
      });

    this.signalR.volunteerLocationUpdated$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((event) => {
        if (event.claimId !== this.claim().id) {
          return;
        }

        this.applyPosition(event.latitude, event.longitude);
        this.locationUpdatedAtUtc.set(event.updatedAtUtc);
      });

    this.signalR.claimMessage$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((message) => {
        if (message.claimId !== this.claim().id) {
          return;
        }

        this.chatMessages.update((messages) =>
          messages.some((entry) => entry.id === message.id) ? messages : [...messages, message]
        );

        if (!this.chatOpen()) {
          this.unreadCount.update((count) => count + 1);
        }

        this.scrollChatSoon();
      });
  }

  ngAfterViewInit(): void {
    window.setTimeout(() => this.initMap(), 120);
  }

  ngOnDestroy(): void {
    this.stopTracking();
    this.destroyMap();
    this.revokeProofPreview();
    void this.signalR.leaveClaimGroup(this.claim().id);
  }

  protected toggleExpanded(): void {
    this.expanded.update((value) => !value);
    if (this.expanded()) {
      window.setTimeout(() => this.map?.invalidateSize(), 60);
    }
  }

  protected navigateToPickup(): void {
    const claim = this.claim();
    const url = `https://www.google.com/maps/dir/?api=1&destination=${claim.latitude},${claim.longitude}`;
    window.open(url, '_blank', 'noopener,noreferrer');
  }

  protected callHref(): string {
    return `tel:${(this.volunteerPhone() ?? '').replace(/\s+/g, '')}`;
  }

  protected assignVolunteer(): void {
    const name = this.volunteerNameInput().trim();

    if (!name) {
      this.messages.add({
        severity: 'error',
        summary: 'Volunteer name required',
        detail: 'Enter the volunteer who will deliver this pickup.'
      });
      return;
    }

    if (this.assigning()) {
      return;
    }

    this.assigning.set(true);
    this.claims
      .assignVolunteer(this.claim().id, {
        volunteerName: name,
        volunteerPhone: this.volunteerPhoneInput().trim() || null,
        volunteerVehicleNo: this.volunteerVehicleInput().trim() || null
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (updated) => {
          this.assigning.set(false);
          this.applyClaim(updated);
          this.changed.emit();
          this.messages.add({
            severity: 'success',
            summary: 'Volunteer saved',
            detail: `${updated.volunteerName ?? name} is linked to this pickup.`,
            life: 4000
          });
        },
        error: (error: unknown) => {
          this.assigning.set(false);
          this.messages.add({
            severity: 'error',
            summary: 'Could not assign volunteer',
            detail: problemMessage(error, 'Please refresh and try again.'),
            life: 6000
          });
        }
      });
  }

  protected markOnTheWay(): void {
    if (this.markingOnTheWay() || this.onTheWayAtUtc()) {
      return;
    }

    this.markingOnTheWay.set(true);
    this.claims
      .markOnTheWay(this.claim().id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (updated) => {
          this.markingOnTheWay.set(false);
          this.applyClaim(updated);
          this.changed.emit();
          this.messages.add({
            severity: 'success',
            summary: 'Volunteer is on the way',
            detail: 'The donor can now follow the live timeline and chat.',
            life: 4000
          });
        },
        error: (error: unknown) => {
          this.markingOnTheWay.set(false);
          this.messages.add({
            severity: 'error',
            summary: 'Could not start the trip',
            detail: problemMessage(error, 'Please refresh and try again.'),
            life: 6000
          });
        }
      });
  }

  protected onProofSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';

    if (!file) {
      return;
    }

    const extension = file.name.slice(file.name.lastIndexOf('.')).toLowerCase();

    if (!['.jpg', '.jpeg', '.png', '.webp'].includes(extension) || !file.type.startsWith('image/')) {
      this.messages.add({
        severity: 'error',
        summary: 'Invalid proof photo',
        detail: 'Choose a JPG, PNG or WebP image.'
      });
      return;
    }

    if (file.size <= 0 || file.size > 5 * 1024 * 1024) {
      this.messages.add({
        severity: 'error',
        summary: 'Proof photo too large',
        detail: 'The pickup proof must be 5 MB or smaller.'
      });
      return;
    }

    this.revokeProofPreview();
    this.selectedProof.set(file);
    this.proofPreview.set(URL.createObjectURL(file));
  }

  protected uploadProof(): void {
    const file = this.selectedProof();

    if (!file || this.uploadingProof()) {
      return;
    }

    this.uploadingProof.set(true);
    this.claims
      .uploadPickupProof(this.claim().id, file)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (updated) => {
          this.uploadingProof.set(false);
          this.selectedProof.set(null);
          this.revokeProofPreview();
          this.proofPreview.set(null);
          this.proofPhotoUrl.set(updated.pickupProofPhotoUrl);
          this.changed.emit();
          this.messages.add({
            severity: 'success',
            summary: 'Pickup proof uploaded',
            detail: 'The donor can now preview the proof photo.',
            life: 4000
          });
        },
        error: (error: unknown) => {
          this.uploadingProof.set(false);
          this.messages.add({
            severity: 'error',
            summary: 'Proof upload failed',
            detail: problemMessage(error, 'Please choose the photo again and retry.'),
            life: 6000
          });
        }
      });
  }

  protected proofSrc(): string | null {
    return assetUrl(this.proofPhotoUrl());
  }

  protected proofPreviewSrc(): string | null {
    return this.proofPreview();
  }

  protected toggleTracking(): void {
    if (this.tracking()) {
      this.stopTracking();
      return;
    }

    this.startTracking();
  }

  protected startTracking(): void {
    if (!('geolocation' in navigator)) {
      this.messages.add({
        severity: 'error',
        summary: 'GPS unavailable',
        detail: 'This browser cannot share a live volunteer location.'
      });
      return;
    }

    if (this.tracking()) {
      return;
    }

    this.trackingBusy.set(true);
    this.lastLocationSentAt = 0;

    this.watchId = navigator.geolocation.watchPosition(
      (position) => {
        this.trackingBusy.set(false);
        this.tracking.set(true);
        const latitude = Number(position.coords.latitude.toFixed(6));
        const longitude = Number(position.coords.longitude.toFixed(6));
        this.applyPosition(latitude, longitude);

        const now = Date.now();
        if (now - this.lastLocationSentAt >= 8_000) {
          this.lastLocationSentAt = now;
          void this.signalR
            .updateVolunteerLocation(this.claim().id, latitude, longitude)
            .catch(() => undefined);
        }
      },
      () => {
        this.trackingBusy.set(false);
        this.tracking.set(false);
        this.stopTracking();
        this.messages.add({
          severity: 'error',
          summary: 'Live tracking denied',
          detail: 'Allow location access to share the volunteer pin with the donor.',
          life: 6500
        });
      },
      { enableHighAccuracy: true, maximumAge: 5_000, timeout: 15_000 }
    );
  }

  protected stopTracking(): void {
    if (this.watchId !== null) {
      navigator.geolocation.clearWatch(this.watchId);
      this.watchId = null;
    }

    this.trackingBusy.set(false);
    this.tracking.set(false);
  }

  protected toggleChat(): void {
    this.chatOpen.update((open) => !open);

    if (this.chatOpen()) {
      this.unreadCount.set(0);
      if (!this.chatLoaded) {
        this.loadChat(this.claim().id);
      }
      this.scrollChatSoon();
    }
  }

  protected sendMessage(text?: string): void {
    const message = (text ?? this.chatDraft()).trim();

    if (!message || this.sendingMessage()) {
      return;
    }

    this.sendingMessage.set(true);
    this.chatError.set(null);

    this.signalR
      .sendClaimMessage(this.claim().id, message)
      .then(() => {
        this.sendingMessage.set(false);
        this.chatDraft.set('');
        this.scrollChatSoon();
      })
      .catch((error: unknown) => {
        this.sendingMessage.set(false);
        this.chatError.set(
          error instanceof Error ? error.message : 'The message could not be sent.'
        );
      });
  }

  protected onChatInput(event: Event): void {
    this.chatDraft.set((event.target as HTMLInputElement).value);
  }

  protected isMine(message: ClaimMessageDto): boolean {
    return message.senderUserId === this.auth.currentUser()?.id;
  }

  protected showVolunteerPhone(): string {
    return this.volunteerPhone() ?? 'Not shared';
  }

  protected showVehicle(): string {
    return this.volunteerVehicleNo() ?? 'Not shared';
  }

  protected timeLabel(value: string | null): string {
    if (!value) {
      return '';
    }

    return new Date(value).toLocaleTimeString('en-IN', {
      hour: '2-digit',
      minute: '2-digit'
    });
  }

  private applyClaim(claim: ClaimTrackingView): void {
    this.status.set(claim.status);
    this.volunteerName.set(claim.volunteerName ?? claim.assignedVolunteerName);
    this.volunteerPhone.set(claim.volunteerPhone);
    this.volunteerVehicleNo.set(claim.volunteerVehicleNo);
    this.volunteerAssignedAtUtc.set(claim.volunteerAssignedAtUtc);
    this.onTheWayAtUtc.set(claim.onTheWayAtUtc);
    this.pickedUpAtUtc.set(claim.pickedUpAtUtc);
    this.proofPhotoUrl.set(claim.pickupProofPhotoUrl);
    this.locationUpdatedAtUtc.set(claim.locationUpdatedAtUtc);

    this.volunteerNameInput.set(claim.volunteerName ?? claim.assignedVolunteerName ?? '');
    this.volunteerPhoneInput.set(claim.volunteerPhone ?? '');
    this.volunteerVehicleInput.set(claim.volunteerVehicleNo ?? '');

    if (claim.lastKnownLat !== null && claim.lastKnownLng !== null) {
      this.applyPosition(claim.lastKnownLat, claim.lastKnownLng);
    }
  }

  private applyPosition(latitude: number, longitude: number): void {
    this.volunteerPosition.set({ latitude, longitude });

    if (!this.map) {
      return;
    }

    if (!this.volunteerMarker) {
      this.volunteerMarker = L.marker([latitude, longitude], {
        icon: this.pinIcon('#4f46e5', '#4338ca', 'Volunteer'),
        zIndexOffset: 500
      }).addTo(this.map);
    } else {
      this.volunteerMarker.setLatLng([latitude, longitude]);
    }

    this.map.setView([latitude, longitude], Math.max(this.map.getZoom(), 13));
  }

  private initMap(): void {
    const host = this.mapHost?.nativeElement;

    if (!host) {
      return;
    }

    this.destroyMap();

    const claim = this.claim();
    const position = this.volunteerPosition();
    const center: [number, number] = position
      ? [position.latitude, position.longitude]
      : [claim.latitude, claim.longitude];

    const map = L.map(host, {
      center,
      zoom: position ? 14 : 13,
      zoomControl: true
    });

    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '&copy; OpenStreetMap contributors'
    }).addTo(map);

    this.pickupMarker = L.marker([claim.latitude, claim.longitude], {
      icon: this.pinIcon('#059669', '#047857', 'Pickup point')
    })
      .bindTooltip('Pickup point', { direction: 'top', offset: [0, -38] })
      .addTo(map);

    this.map = map;
    const current = this.volunteerPosition();

    if (current) {
      this.applyPosition(current.latitude, current.longitude);
    }

    window.setTimeout(() => map.invalidateSize(), 80);
    window.setTimeout(() => map.invalidateSize(), 320);
  }

  private destroyMap(): void {
    this.map?.remove();
    this.map = null;
    this.volunteerMarker = null;
    this.pickupMarker = null;
  }

  private loadChat(claimId: string): void {
    this.claims
      .getMessages(claimId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (messages) => {
          this.chatLoaded = true;
          this.chatMessages.set(messages);
          this.scrollChatSoon();
        },
        error: (error: unknown) => {
          this.chatLoaded = true;
          this.chatError.set(problemMessage(error, 'Chat history could not be loaded.'));
        }
      });
  }

  private scrollChatSoon(): void {
    window.setTimeout(() => {
      const element = this.chatScroll?.nativeElement;
      if (element) {
        element.scrollTop = element.scrollHeight;
      }
    }, 60);
  }

  private revokeProofPreview(): void {
    const preview = this.proofPreview();

    if (preview?.startsWith('blob:')) {
      URL.revokeObjectURL(preview);
    }
  }

  private haversine(lat1: number, lon1: number, lat2: number, lon2: number): number {
    const toRadians = (degrees: number): number => (degrees * Math.PI) / 180;
    const dLat = toRadians(lat2 - lat1);
    const dLon = toRadians(lon2 - lon1);
    const a =
      Math.sin(dLat / 2) ** 2 +
      Math.cos(toRadians(lat1)) * Math.cos(toRadians(lat2)) * Math.sin(dLon / 2) ** 2;

    return Math.round(6371 * 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a)) * 10) / 10;
  }

  private pinIcon(fill: string, stroke: string, label: string): L.DivIcon {
    const svg = `
      <svg xmlns="http://www.w3.org/2000/svg" width="32" height="44" viewBox="0 0 32 44" fill="none" role="img" aria-label="${label}">
        <path d="M16 42.5s12.5-15.7 12.5-25A12.5 12.5 0 1 0 3.5 17.5c0 9.3 12.5 25 12.5 25Z"
              fill="${fill}" stroke="${stroke}" stroke-width="1.5"/>
        <circle cx="16" cy="16.5" r="5" fill="#ffffff" fill-opacity="0.92"/>
      </svg>`;

    return L.divIcon({
      className: 'tracking-map__pin',
      html: svg,
      iconSize: [32, 44],
      iconAnchor: [16, 42]
    });
  }
}
