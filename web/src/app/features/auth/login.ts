import { Component, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { Auth } from '../../core/auth';
import { describe } from '../../core/errors';
import { Logo } from '../../shared/logo';
import { ErrorNote } from '../../shared/ui';

@Component({
  imports: [ReactiveFormsModule, ErrorNote, Logo],
  template: `
    <div class="grid min-h-dvh lg:grid-cols-2">
    <section class="hero m-4 hidden flex-col justify-between p-12 lg:flex" aria-label="About FreelanceLedger">
      <app-logo />
      <div>
        <p class="max-w-md font-display text-5xl leading-[1.05] font-bold tracking-tight">You design the product. Keep proof of what it earned.</p>
        <ul class="mt-10 flex flex-col gap-3">
          @for (point of points; track point) {
            <li class="flex items-center gap-3 text-white/85">
              <span class="flex size-6 shrink-0 items-center justify-center rounded-full bg-pop text-xs font-bold text-ink" aria-hidden="true">✓</span>{{ point }}
            </li>
          }
        </ul>
      </div>
      <p class="text-sm text-muted">Made for independent designers in India.</p>
    </section>
    <main class="mx-auto flex w-full max-w-sm flex-col justify-center px-6 py-10">
      <app-logo class="mb-10 lg:hidden" />
      <p class="eyebrow text-accent">For independent designers</p>
      <h1 class="mt-2 mb-8 text-4xl leading-tight font-bold tracking-tight">Income records you can show.</h1>

      @if (!sentTo()) {
        <form [formGroup]="who" (ngSubmit)="send()" class="flex flex-col gap-4">
          <label class="field">Email or mobile number
            <input class="input" formControlName="identifier" autocomplete="username" autocapitalize="none" />
          </label>
          <button class="btn-primary" [disabled]="who.invalid || busy()">Send me a code</button>
        </form>
      } @else {
        <form [formGroup]="proof" (ngSubmit)="verify()" class="flex flex-col gap-4">
          <p class="text-muted">Enter the 6-digit code sent to <b class="text-ink">{{ sentTo() }}</b>.</p>
          <label class="field">Code
            <input class="input text-center text-2xl tracking-[0.4em]" formControlName="code" inputmode="numeric" autocomplete="one-time-code" maxlength="6" />
          </label>
          <button class="btn-primary" [disabled]="proof.invalid || busy()">Sign in</button>
          <button type="button" class="btn-quiet" (click)="restart()">Use a different address</button>
        </form>
      }
      <app-error [message]="error()" />
    </main>
    </div>`,
})
export class Login {
  readonly next = input<string>();
  protected readonly points = [
    'Numbered receipts anyone can verify by QR code',
    'Cash payments your clients confirm from a link',
    'Income statements for ITR, loans and visas',
  ];
  private readonly auth = inject(Auth);
  private readonly router = inject(Router);
  private readonly forms = inject(FormBuilder).nonNullable;

  protected readonly who = this.forms.group({ identifier: ['', Validators.required] });
  protected readonly proof = this.forms.group({ code: ['', [Validators.required, Validators.pattern(/^\d{6}$/)]] });
  protected readonly sentTo = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected send() {
    const identifier = this.who.getRawValue().identifier.trim();
    return this.attempt(async () => {
      await this.auth.requestCode(identifier);
      this.sentTo.set(identifier);
    });
  }

  protected verify() {
    return this.attempt(async () => {
      await this.auth.verify(this.sentTo(), this.proof.getRawValue().code);
      const next = this.next();
      await this.router.navigateByUrl(next?.startsWith('/') && !next.startsWith('//') ? next : '/');
    });
  }

  protected restart() {
    this.sentTo.set('');
    this.proof.reset();
    this.error.set('');
  }

  private async attempt(work: () => Promise<void>) {
    this.busy.set(true);
    this.error.set('');
    try { await work(); }
    catch (error) { this.error.set(describe(error)); }
    finally { this.busy.set(false); }
  }
}
