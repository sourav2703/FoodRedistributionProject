/**
 * The API serialises every timestamp with a trailing `Z`. Older/defensive payloads (and
 * datetime strings copied straight out of SQL Server) may omit timezone information, which
 * `new Date(value)` would read in the browser's local zone. `parseUtc` pins those values to
 * UTC before parsing.
 */
export function parseUtc(value: string | Date): Date {
  if (value instanceof Date) {
    return value;
  }

  const trimmed = value.trim();
  const hasTimeZone = /(Z|[+-]\d{2}:?\d{2})$/i.test(trimmed);

  return new Date(hasTimeZone ? trimmed : `${trimmed}Z`);
}

/** Formats a UTC timestamp in Indian Standard Time (IST, UTC+05:30). */
export function formatIst(
  value: string | Date,
  options: Intl.DateTimeFormatOptions = {
    day: '2-digit',
    month: 'short',
    hour: '2-digit',
    minute: '2-digit'
  }
): string {
  const date = parseUtc(value);

  if (Number.isNaN(date.getTime())) {
    return '—';
  }

  return new Intl.DateTimeFormat('en-IN', {
    timeZone: 'Asia/Kolkata',
    ...options
  }).format(date);
}
