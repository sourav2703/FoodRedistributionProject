import { environment } from '../../../environments/environment';

/** Removes a trailing slash so base and path never become `//`. */
function apiBase(): string {
  return (environment.apiBaseUrl ?? '').replace(/\/+$/, '');
}

/**
 * Resolves a relative `/api` or `/hubs` URL against the configured backend origin. In development
 * the base is empty and the Angular proxy keeps relative URLs working; in production the base is
 * the deployed ASP.NET host.
 */
export function withApiBase(url: string): string {
  if (!url || /^https?:\/\//i.test(url)) {
    return url;
  }

  const base = apiBase();
  return base ? `${base}${url.startsWith('/') ? '' : '/'}${url}` : url;
}

/** Resolves backend-returned asset paths (listing photos) for `<img [src]>` bindings. */
export function assetUrl(url: string | null | undefined): string | null {
  return url ? withApiBase(url) : null;
}
