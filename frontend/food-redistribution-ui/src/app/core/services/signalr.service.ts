import { Injectable, NgZone, computed, effect, inject, signal } from '@angular/core';
import {
  HubConnection,
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel
} from '@microsoft/signalr';
import { Observable, Subject } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  ClaimMessageDto,
  ClaimStatusUpdatedEvent,
  ListingExpiredEvent,
  ListingUpdatedEvent,
  NewListingAvailableEvent,
  QualityAlertLoggedEvent,
  VolunteerLocationUpdatedEvent
} from '../models/listing.models';
import { AuthService } from '../auth/auth.service';

export type SignalRConnectionState = 'connected' | 'reconnecting' | 'disconnected';

/**
 * Single SignalR connection to /hubs/food-rescue. The hub only broadcasts; this service
 * exposes the connection state as a signal and the four operational events as hot streams.
 * It connects automatically once an approved user is signed in and stops on logout.
 */
@Injectable({ providedIn: 'root' })
export class SignalRService {
  private readonly auth = inject(AuthService);
  private readonly zone = inject(NgZone);

  private readonly _connectionState = signal<SignalRConnectionState>('disconnected');
  readonly connectionState = this._connectionState.asReadonly();
  readonly isLive = computed(() => this._connectionState() === 'connected');

  private readonly newListingSubject = new Subject<NewListingAvailableEvent>();
  private readonly listingUpdatedSubject = new Subject<ListingUpdatedEvent>();
  private readonly listingExpiredSubject = new Subject<ListingExpiredEvent>();
  private readonly qualityAlertSubject = new Subject<QualityAlertLoggedEvent>();
  private readonly claimStatusSubject = new Subject<ClaimStatusUpdatedEvent>();
  private readonly volunteerLocationSubject = new Subject<VolunteerLocationUpdatedEvent>();
  private readonly claimMessageSubject = new Subject<ClaimMessageDto>();

  readonly newListing$: Observable<NewListingAvailableEvent> =
    this.newListingSubject.asObservable();
  readonly listingUpdated$: Observable<ListingUpdatedEvent> =
    this.listingUpdatedSubject.asObservable();
  readonly listingExpired$: Observable<ListingExpiredEvent> =
    this.listingExpiredSubject.asObservable();
  readonly qualityAlert$: Observable<QualityAlertLoggedEvent> =
    this.qualityAlertSubject.asObservable();
  readonly claimStatusUpdated$: Observable<ClaimStatusUpdatedEvent> =
    this.claimStatusSubject.asObservable();
  readonly volunteerLocationUpdated$: Observable<VolunteerLocationUpdatedEvent> =
    this.volunteerLocationSubject.asObservable();
  readonly claimMessage$: Observable<ClaimMessageDto> =
    this.claimMessageSubject.asObservable();

  private connection: HubConnection | null = null;
  private starting = false;
  private restartTimer: ReturnType<typeof setTimeout> | null = null;
  private readonly joinedClaimIds = new Set<string>();

  constructor() {
    // Keep the hub in sync with auth state: connect for approved accounts, drop on logout.
    effect(
      () => {
        const isAuthenticated = this.auth.isAuthenticated();
        const isApproved = this.auth.verificationStatus() === 'Approved';

        if (isAuthenticated && isApproved) {
          void this.start();
        } else {
          this.stop();
        }
      },
      { allowSignalWrites: true }
    );
  }

  /** Opens the hub connection if an approved session exists and the hub is not already live. */
  async start(): Promise<void> {
    if (!this.auth.isAuthenticated() || this.auth.verificationStatus() !== 'Approved') {
      return;
    }

    if (
      this.starting ||
      (this.connection && this.connection.state !== HubConnectionState.Disconnected)
    ) {
      return;
    }

    this.starting = true;

    try {
      if (!this.connection) {
        this.connection = this.buildConnection();
      }

      await this.connection.start();

      if (!this.auth.isAuthenticated()) {
        this.stop();
        return;
      }

      this.setState('connected');
      await this.rejoinClaimGroups();
    } catch {
      this.setState('disconnected');
      this.scheduleRestart();
    } finally {
      this.starting = false;
    }
  }

  /** Closes the hub connection and cancels any pending reconnect attempt. */
  stop(): void {
    if (this.restartTimer) {
      clearTimeout(this.restartTimer);
      this.restartTimer = null;
    }

    const connection = this.connection;
    this.connection = null;

    if (connection) {
      void connection.stop().catch(() => undefined);
    }

    this.setState('disconnected');
    this.joinedClaimIds.clear();
  }

  /** Joins a claim-scoped group so the panel receives status, GPS and chat events. */
  async joinClaimGroup(claimId: string): Promise<void> {
    this.joinedClaimIds.add(claimId);

    try {
      await this.invoke('JoinClaimGroup', claimId);
    } catch {
      // Reconnect logic replays all tracked claim groups.
    }
  }

  async leaveClaimGroup(claimId: string): Promise<void> {
    this.joinedClaimIds.delete(claimId);

    try {
      await this.invoke('LeaveClaimGroup', claimId);
    } catch {
      // A closed connection has already dropped the server-side group membership.
    }
  }

  async updateVolunteerLocation(
    claimId: string,
    latitude: number,
    longitude: number
  ): Promise<void> {
    await this.invoke('UpdateVolunteerLocation', claimId, latitude, longitude);
  }

  async sendClaimMessage(claimId: string, message: string): Promise<void> {
    await this.invoke('SendClaimMessage', claimId, message);
  }

  private async invoke(method: string, ...args: unknown[]): Promise<void> {
    await this.start();

    if (!this.connection || this.connection.state !== HubConnectionState.Connected) {
      throw new Error('Live tracking is not connected.');
    }

    await this.connection.invoke(method, ...args);
  }

  private async rejoinClaimGroups(): Promise<void> {
    if (!this.connection || this.connection.state !== HubConnectionState.Connected) {
      return;
    }

    for (const claimId of this.joinedClaimIds) {
      try {
        await this.connection.invoke('JoinClaimGroup', claimId);
      } catch {
        // Keep the set; a later reconnect will retry.
      }
    }
  }

  private buildConnection(): HubConnection {
    const connection = new HubConnectionBuilder()
      .withUrl(environment.hubUrl, {
        accessTokenFactory: () => this.auth.accessToken() ?? ''
      })
      .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
      .configureLogging(LogLevel.Warning)
      .build();

    connection.on('NewListingAvailable', (payload: NewListingAvailableEvent) =>
      this.emit(this.newListingSubject, payload)
    );
    connection.on('ListingUpdated', (payload: ListingUpdatedEvent) =>
      this.emit(this.listingUpdatedSubject, payload)
    );
    connection.on('ListingExpired', (payload: ListingExpiredEvent) =>
      this.emit(this.listingExpiredSubject, payload)
    );
    connection.on('QualityAlertLogged', (payload: QualityAlertLoggedEvent) =>
      this.emit(this.qualityAlertSubject, payload)
    );
    connection.on('ClaimStatusUpdated', (payload: ClaimStatusUpdatedEvent) =>
      this.emit(this.claimStatusSubject, payload)
    );
    connection.on('VolunteerLocationUpdated', (payload: VolunteerLocationUpdatedEvent) =>
      this.emit(this.volunteerLocationSubject, payload)
    );
    connection.on('ReceiveClaimMessage', (payload: ClaimMessageDto) =>
      this.emit(this.claimMessageSubject, payload)
    );

    connection.onreconnecting(() => this.setState('reconnecting'));
    connection.onreconnected(() => {
      this.setState('connected');
      void this.rejoinClaimGroups();
    });
    connection.onclose(() => {
      if (this.connection === connection) {
        this.connection = null;
      }
      this.setState('disconnected');
      if (this.auth.isAuthenticated() && this.auth.verificationStatus() === 'Approved') {
        this.scheduleRestart();
      }
    });

    return connection;
  }

  private scheduleRestart(): void {
    if (this.restartTimer) {
      return;
    }

    this.restartTimer = setTimeout(() => {
      this.restartTimer = null;
      if (this.auth.isAuthenticated() && this.auth.verificationStatus() === 'Approved') {
        void this.start();
      }
    }, 5000);
  }

  private setState(state: SignalRConnectionState): void {
    this.zone.run(() => this._connectionState.set(state));
  }

  private emit<T>(subject: Subject<T>, payload: T): void {
    this.zone.run(() => subject.next(payload));
  }
}
