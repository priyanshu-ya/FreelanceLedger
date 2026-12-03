import { Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Api } from '../../core/api';
import { Auth } from '../../core/auth';
import { describe } from '../../core/errors';
import { Profile } from '../../core/models';
import { ErrorNote, Header } from '../../shared/ui';

@Component({
  imports: [ReactiveFormsModule, RouterLink, Header, ErrorNote],
  template: `
    <app-header heading="Settings" back="/" />
    <form [formGroup]="form" (ngSubmit)="save()">
      <fieldset class="flex min-w-0 flex-col gap-4" [disabled]="!loaded()">
      <p class="text-sm text-muted">These details appear on your invoices. Issued invoices keep the details they had.</p>
      <label class="field">Your name <input class="input" formControlName="displayName" autocomplete="name" /></label>
      <label class="field">Business name <input class="input" formControlName="businessName" autocomplete="organization" /></label>
      <label class="field">Address <textarea class="input" rows="3" formControlName="address"></textarea></label>
      <div class="grid gap-4 sm:grid-cols-2">
        <label class="field">PAN <input class="input uppercase" formControlName="pan" maxlength="10" /></label>
        <label class="field">GSTIN <input class="input uppercase" formControlName="gstin" maxlength="15" /></label>
      </div>
      <label class="field">UPI ID <input class="input" formControlName="upiId" autocapitalize="none" /></label>
      <label class="field">Bank details <textarea class="input" rows="3" formControlName="bankDetails"></textarea></label>
      <app-error [message]="error()" />
      @if (saved()) { <p role="status" class="text-sm text-emerald-700">Saved.</p> }
      <button class="btn-primary" [disabled]="busy() || !loaded()">Save</button>
      </fieldset>
    </form>
    <a routerLink="/activity" class="btn-quiet mt-8 w-full">Activity log</a>
    <div class="mt-8 border-t border-line pt-6">
      <p class="mb-3 text-sm text-muted">Signed in as {{ identity() }}</p>
      <button type="button" class="btn-quiet w-full" (click)="signOut()">Sign out</button>
    </div>`,
})
export class Settings {
  private readonly api = inject(Api);
  private readonly auth = inject(Auth);
  private readonly router = inject(Router);

  protected readonly form = inject(FormBuilder).nonNullable.group({
    displayName: '', businessName: '', address: '', pan: '', gstin: '', upiId: '', bankDetails: '',
  });
  protected readonly identity = signal('');
  protected readonly loaded = signal(false);
  protected readonly busy = signal(false);
  protected readonly saved = signal(false);
  protected readonly error = signal('');

  constructor() {
    this.api.profile().then((p) => this.show(p), (e) => this.error.set(describe(e)));
  }

  private show(profile: Profile) {
    const values = Object.fromEntries(Object.keys(this.form.controls).map((k) => [k, profile[k as keyof Profile] ?? '']));
    this.form.patchValue(values);
    this.identity.set(profile.email ?? profile.phone ?? '');
    this.loaded.set(true);
  }

  protected async save() {
    this.busy.set(true);
    this.saved.set(false);
    this.error.set('');
    try {
      this.show(await this.api.saveProfile(this.form.getRawValue()));
      this.saved.set(true);
    } catch (error) {
      this.error.set(describe(error));
    } finally {
      this.busy.set(false);
    }
  }

  protected async signOut() {
    try {
      await this.auth.signOut();
      await this.router.navigate(['/login']);
    } catch (error) {
      this.error.set(describe(error));
    }
  }
}
