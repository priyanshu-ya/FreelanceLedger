import { HttpClient, HttpErrorResponse, HttpInterceptorFn, HttpRequest } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, firstValueFrom, from, switchMap, throwError } from 'rxjs';

interface TokenResponse { accessToken: string; expiresAt: string; userId: string; tenantId: string; }

export type RefreshResult = 'signedIn' | 'signedOut' | 'unreachable';

@Injectable({ providedIn: 'root' })
export class Auth {
  private readonly http = inject(HttpClient);
  /** Kept in memory only; the long-lived refresh token is an httpOnly cookie. */
  private token?: { value: string; expiresAt: number };
  private pending?: Promise<RefreshResult>;

  get accessToken() { return this.token?.value; }
  get isFresh() { return !!this.token && this.token.expiresAt - Date.now() > 30_000; }

  requestCode(identifier: string) {
    return firstValueFrom(this.http.post('/api/v1/auth/otp/request', { identifier }));
  }

  async verify(identifier: string, code: string) {
    this.accept(await firstValueFrom(this.http.post<TokenResponse>('/api/v1/auth/otp/verify', { identifier, code })));
  }

  /** One refresh at a time, also across tabs, because each refresh replaces the cookie. */
  refresh(): Promise<RefreshResult> {
    this.pending ??= this.locked(() => this.doRefresh()).finally(() => (this.pending = undefined));
    return this.pending;
  }

  async signOut() {
    await firstValueFrom(this.http.post('/api/v1/auth/logout', null));
    this.token = undefined;
  }

  private locked<T>(work: () => Promise<T>): Promise<T> {
    return navigator.locks ? (navigator.locks.request('fl-refresh', work) as Promise<T>) : work();
  }

  private async doRefresh(): Promise<RefreshResult> {
    try {
      this.accept(await firstValueFrom(this.http.post<TokenResponse>('/api/v1/auth/refresh', null)));
      return 'signedIn';
    } catch (error) {
      if (error instanceof HttpErrorResponse && error.status === 401) {
        this.token = undefined;
        return 'signedOut';
      }
      return 'unreachable';
    }
  }

  private accept(response: TokenResponse) {
    this.token = { value: response.accessToken, expiresAt: Date.parse(response.expiresAt) };
  }
}

export const signedIn: CanActivateFn = async (_, state) => {
  const auth = inject(Auth);
  const router = inject(Router);
  if (auth.isFresh || (await auth.refresh()) !== 'signedOut') return true;
  return router.createUrlTree(['/login'], { queryParams: { next: state.url } });
};

export const authInterceptor: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith('/api/') || /\/(auth|public)\//.test(request.url)) return next(request);
  const auth = inject(Auth);
  const router = inject(Router);

  const send = (r: HttpRequest<unknown>) =>
    next(auth.accessToken ? r.clone({ setHeaders: { Authorization: `Bearer ${auth.accessToken}` } }) : r);
  const toLogin = () => void router.navigate(['/login']);
  const ready = auth.isFresh ? Promise.resolve('signedIn' as const) : auth.refresh();

  return from(ready).pipe(
    switchMap(() => send(request)),
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || error.status !== 401) return throwError(() => error);
      return from(auth.refresh()).pipe(switchMap((result) => {
        if (result === 'signedIn') return send(request);
        if (result === 'signedOut') toLogin();
        return throwError(() => error);
      }));
    }),
  );
};
