export type HygieneTone = 'good' | 'fair' | 'poor';

/**
 * Hygiene scores live on a 0–100 scale (the stale-handover penalty subtracts 0.5/100).
 * Older demo rows were accidentally seeded on a 0–5 scale, so a value of 5 or less is
 * promoted to the 100-point scale before display. This keeps every screen showing
 * "5.0 / 5" for a pristine donor rather than "0.3 / 5".
 */
export function toHundredScale(score: number | null | undefined): number {
  const numeric = Number(score ?? 100);

  if (!Number.isFinite(numeric)) {
    return 100;
  }

  const promoted = numeric > 0 && numeric <= 5 ? numeric * 20 : numeric;
  return Math.max(0, Math.min(100, promoted));
}

export function hygieneOutOfFive(score: number | null | undefined): string {
  return (toHundredScale(score) / 20).toFixed(1);
}

export function hygienePercent(score: number | null | undefined): number {
  return Math.round(toHundredScale(score));
}

export function hygieneTone(score: number | null | undefined): HygieneTone {
  const numeric = toHundredScale(score);

  if (numeric >= 90) {
    return 'good';
  }
  if (numeric >= 70) {
    return 'fair';
  }
  return 'poor';
}
