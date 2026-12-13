import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, of, switchMap } from 'rxjs';

export interface LocationSuggestion {
  id: string;
  label: string;
  address: string;
  latitude: number;
  longitude: number;
}

interface PhotonFeature {
  geometry?: { coordinates?: number[] };
  properties?: Record<string, string | undefined>;
}

interface PhotonResponse {
  features?: PhotonFeature[];
}

interface NominatimResult {
  place_id: number;
  display_name: string;
  lat: string;
  lon: string;
}

const PHOTON_URL = 'https://photon.komoot.io/api/';
const NOMINATIM_URL = 'https://nominatim.openstreetmap.org/search';
const INDIA_BBOX = '68.1,6.5,97.4,37.1';

/**
 * Free, key-less address lookup for the Pan-India map pickers. Photon by Komoot is queried
 * first (restricted to India's bounding box) and Nominatim is used automatically as a fallback
 * when Photon is unavailable or returns no matches.
 */
@Injectable({ providedIn: 'root' })
export class LocationSearchService {
  private readonly http = inject(HttpClient);

  search(term: string): Observable<LocationSuggestion[]> {
    const query = term.trim();

    if (query.length < 3) {
      return of([]);
    }

    return this.searchPhoton(query).pipe(
      switchMap((results) =>
        results.length > 0 ? of(results) : this.searchNominatim(query)
      ),
      catchError(() =>
        this.searchNominatim(query).pipe(catchError(() => of([] as LocationSuggestion[])))
      )
    );
  }

  private searchPhoton(query: string): Observable<LocationSuggestion[]> {
    const params = new HttpParams()
      .set('q', query)
      .set('limit', '6')
      .set('bbox', INDIA_BBOX)
      .set('lang', 'en');

    return this.http.get<PhotonResponse>(PHOTON_URL, { params }).pipe(
      map((response) =>
        (response.features ?? [])
          .map((feature) => this.toSuggestion(feature))
          .filter((suggestion): suggestion is LocationSuggestion => suggestion !== null)
          .slice(0, 6)
      )
    );
  }

  private searchNominatim(query: string): Observable<LocationSuggestion[]> {
    const params = new HttpParams()
      .set('q', query)
      .set('format', 'jsonv2')
      .set('limit', '6')
      .set('countrycodes', 'in')
      .set('addressdetails', '1');

    return this.http.get<NominatimResult[]>(NOMINATIM_URL, { params }).pipe(
      map((results) =>
        results
          .map((result) => {
            const latitude = Number(result.lat);
            const longitude = Number(result.lon);

            if (!Number.isFinite(latitude) || !Number.isFinite(longitude)) {
              return null;
            }

            const address = result.display_name.slice(0, 500);
            return {
              id: `nominatim-${result.place_id}`,
              label: this.shortLabel(address),
              address,
              latitude,
              longitude
            } satisfies LocationSuggestion;
          })
          .filter((suggestion): suggestion is LocationSuggestion => suggestion !== null)
      )
    );
  }

  private toSuggestion(feature: PhotonFeature): LocationSuggestion | null {
    const coordinates = feature.geometry?.coordinates;

    if (!coordinates || coordinates.length < 2) {
      return null;
    }

    const longitude = Number(coordinates[0]);
    const latitude = Number(coordinates[1]);

    if (!Number.isFinite(latitude) || !Number.isFinite(longitude)) {
      return null;
    }

    const properties = feature.properties ?? {};
    const streetLine = [properties['housenumber'], properties['street']]
      .filter((part): part is string => !!part && part.trim().length > 0)
      .join(' ');

    const parts = [
      properties['name'],
      streetLine,
      properties['locality'] ?? properties['district'],
      properties['city'],
      properties['state'],
      properties['postcode'],
      properties['country']
    ]
      .map((part) => (part ?? '').trim())
      .filter((part, index, all) => part.length > 0 && all.indexOf(part) === index);

    const address = parts.join(', ').slice(0, 500);
    const labelParts = [
      properties['name'],
      streetLine,
      properties['locality'] ?? properties['district'] ?? properties['city'],
      properties['postcode']
    ]
      .map((part) => (part ?? '').trim())
      .filter((part, index, all) => part.length > 0 && all.indexOf(part) === index);

    return {
      id: `photon-${latitude}-${longitude}-${address.length}`,
      label: labelParts.join(', ') || address || 'Pinned location',
      address: address || labelParts.join(', '),
      latitude,
      longitude
    };
  }

  private shortLabel(displayName: string): string {
    const parts = displayName.split(',').map((part) => part.trim()).filter(Boolean);
    return parts.slice(0, 3).join(', ') || displayName;
  }
}
