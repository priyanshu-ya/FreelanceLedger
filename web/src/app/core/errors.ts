import { HttpErrorResponse } from '@angular/common/http';

/** A sentence to show the user, taken from the API's problem details when there is one. */
export function describe(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) return 'Something went wrong. Please try again.';
  if (error.status === 0) return 'You appear to be offline. Check your connection and try again.';
  const body = error.error as { detail?: string; errors?: Record<string, string[]> } | null;
  // A server error without the API's own explanation comes from a proxy that could not reach it.
  if (error.status >= 500 && !body?.detail) return 'The server cannot be reached. Try again in a moment.';
  const fields = body?.errors ? Object.values(body.errors).flat() : [];
  return fields.length ? fields.join(' ') : (body?.detail ?? 'Something went wrong. Please try again.');
}
