import { HttpErrorResponse } from '@angular/common/http';
import { ProblemDetails } from '../models/auth.models';

/** Extracts an RFC 7807 body from a failed HttpClient call, tolerating any error shape. */
export function toProblemDetails(error: unknown): ProblemDetails | null {
  if (error instanceof HttpErrorResponse && error.error && typeof error.error === 'object') {
    return error.error as ProblemDetails;
  }
  return null;
}

/** Human-readable message from ProblemDetails.detail, the first validation error, or a fallback. */
export function problemMessage(error: unknown, fallback = 'Something went wrong. Please try again.'): string {
  const problem = toProblemDetails(error);

  if (problem?.errors) {
    const first = Object.values(problem.errors).flat().find((message) => !!message);
    if (first) {
      return first;
    }
  }

  if (problem?.detail) {
    return problem.detail;
  }

  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) {
      return 'Cannot reach the API. Is the backend running on http://localhost:5163?';
    }
    return error.message || fallback;
  }

  return fallback;
}

/** Flattens ValidationProblemDetails.errors into form-friendly messages keyed by field name. */
export function validationErrors(error: unknown): Record<string, string> {
  const problem = toProblemDetails(error);
  const result: Record<string, string> = {};

  if (!problem?.errors) {
    return result;
  }

  for (const [key, messages] of Object.entries(problem.errors)) {
    const field = key.split('.').pop() ?? key;
    const message = messages.find((entry) => !!entry);
    if (message) {
      result[field.charAt(0).toLowerCase() + field.slice(1)] = message;
    }
  }

  return result;
}
