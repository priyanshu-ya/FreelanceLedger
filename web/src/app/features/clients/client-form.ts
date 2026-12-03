import { Component, OnInit, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { Api } from '../../core/api';
import { describe } from '../../core/errors';
import { ErrorNote, Header } from '../../shared/ui';

@Component({
  imports: [ReactiveFormsModule, Header, ErrorNote],
  template: `
    <app-header [heading]="id() ? 'Edit client' : 'New client'" [back]="id() ? '/clients/' + id() : '/clients'" />
    <form [formGroup]="form" (ngSubmit)="save()">
      <fieldset class="flex min-w-0 flex-col gap-4" [disabled]="!ready()">
      <label class="field">Name <input class="input" formControlName="name" /></label>
      <label class="field">Phone <input class="input" type="tel" formControlName="phone" /></label>
      <label class="field">Email <input class="input" type="email" formControlName="email" /></label>
      <label class="field">Default rate (₹) <input class="input" type="number" inputmode="decimal" min="0" step="0.01" formControlName="defaultRate" /></label>
      <label class="field">Notes <textarea class="input" rows="3" formControlName="notes"></textarea></label>
      <app-error [message]="error()" />
      <button class="btn-primary" [disabled]="form.invalid || busy() || !ready()">Save client</button>
      </fieldset>
    </form>`,
})
export class ClientForm implements OnInit {
  readonly id = input<string>();
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly forms = inject(FormBuilder);

  protected readonly form = this.forms.group({
    name: this.forms.nonNullable.control('', [Validators.required, Validators.maxLength(200)]),
    phone: this.forms.nonNullable.control(''),
    email: this.forms.nonNullable.control(''),
    defaultRate: this.forms.control<number | null>(null, Validators.min(0)),
    notes: this.forms.nonNullable.control(''),
  });
  protected readonly ready = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  async ngOnInit() {
    const id = this.id();
    try {
      if (id) {
        const c = await this.api.client(id);
        this.form.patchValue({ name: c.name, phone: c.phone ?? '', email: c.email ?? '', defaultRate: c.defaultRate, notes: c.notes ?? '' });
      }
      this.ready.set(true);
    } catch (error) {
      this.error.set(describe(error));
    }
  }

  protected async save() {
    this.busy.set(true);
    this.error.set('');
    const v = this.form.getRawValue();
    try {
      const saved = await this.api.saveClient(this.id(), {
        name: v.name!, phone: v.phone || null, email: v.email || null, notes: v.notes || null, defaultRate: v.defaultRate,
      });
      await this.router.navigate(['/clients', saved.id], { replaceUrl: true });
    } catch (error) {
      this.error.set(describe(error));
    } finally {
      this.busy.set(false);
    }
  }
}
