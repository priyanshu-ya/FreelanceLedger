import { Component, inject, input, resource, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Api } from '../../core/api';
import { describe } from '../../core/errors';
import { DayPipe, InrPipe, whatsAppLink } from '../../core/format';
import { billingTypes } from '../../core/models';
import { ConfirmButton, ErrorNote, Header, StatusChip } from '../../shared/ui';
import { PaymentRows } from '../payments/payment-rows';

@Component({
  imports: [RouterLink, Header, ErrorNote, ConfirmButton, StatusChip, PaymentRows, InrPipe, DayPipe],
  template: `
    @if (client.hasValue()) {
      @let c = client.value();
      <app-header [heading]="c.name" back="/clients"><a routerLink="edit" class="btn-quiet">Edit</a></app-header>
      <div class="card space-y-1">
        @if (c.phone) { <p><a class="text-accent" [href]="'tel:' + c.phone">{{ c.phone }}</a> · <a class="text-accent" [href]="whatsApp(c.phone)" target="_blank" rel="noopener">WhatsApp</a></p> }
        @if (c.email) { <p><a class="text-accent" [href]="'mailto:' + c.email">{{ c.email }}</a></p> }
        @if (c.defaultRate !== null) { <p class="text-muted">Default rate {{ c.defaultRate | inr }}</p> }
        @if (c.notes) { <p class="whitespace-pre-line text-muted">{{ c.notes }}</p> }
        @if (!c.phone && !c.email && !c.notes && c.defaultRate === null) { <p class="text-muted">No details yet.</p> }
      </div>
      <a class="btn-primary mt-3 w-full" routerLink="/payments/new" [queryParams]="{ clientId: c.id }">Record payment</a>
      <div class="mt-3 grid grid-cols-2 gap-3">
        <a class="btn-quiet" routerLink="/invoices/new" [queryParams]="{ clientId: c.id }">New invoice</a>
        <a class="btn-quiet" routerLink="/projects/new" [queryParams]="{ clientId: c.id }">New project</a>
      </div>

      @if (payments.hasValue() && payments.value().items.length) {
        <div class="mt-8 mb-2 flex items-center justify-between">
          <h2 class="eyebrow">Recent payments</h2>
          @if (payments.value().total > payments.value().items.length) {
            <a class="text-sm text-accent" routerLink="/payments" [queryParams]="{ clientId: c.id }">See all {{ payments.value().total }}</a>
          }
        </div>
        <app-payment-rows [payments]="payments.value().items" />
      }
      @if (projects.hasValue() && projects.value().items.length) {
        <h2 class="eyebrow mt-8 mb-2">Projects</h2>
        <div class="list">
          @for (p of projects.value().items; track p.id) {
            <a class="row" [routerLink]="['/projects', p.id]"><span><b class="block">{{ p.title }}</b><span class="text-sm text-muted">{{ billing[p.billingType] }}</span></span><b>{{ p.totalAmount | inr }}</b></a>
          }
        </div>
      }
      @if (invoices.hasValue() && invoices.value().items.length) {
        <div class="mt-8 mb-2 flex items-center justify-between">
          <h2 class="eyebrow">Recent invoices</h2>
          @if (invoices.value().total > invoices.value().items.length) {
            <a class="text-sm text-accent" routerLink="/invoices" [queryParams]="{ clientId: c.id }">See all {{ invoices.value().total }}</a>
          }
        </div>
        <div class="list">
          @for (i of invoices.value().items; track i.id) {
            <a class="row" [routerLink]="['/invoices', i.id]"><span><b class="block">{{ i.number ?? 'Draft' }}</b><span class="text-sm text-muted">{{ i.issueDate | day }}</span></span>
              <span class="text-right"><b class="block">{{ i.total | inr }}</b><app-status [status]="i.status" /></span></a>
          }
        </div>
      }
      <app-error [message]="error()" />
      <app-confirm class="mt-8 block" label="Delete client" (confirmed)="remove()" />
    } @else {
      <app-header heading="Client" back="/clients" />
      @if (client.error()) { <app-error message="This client could not be loaded. They may have been deleted; their invoices and payments are kept." /> }
    }`,
})
export class ClientDetail {
  readonly id = input.required<string>();
  private readonly api = inject(Api);
  private readonly router = inject(Router);

  protected readonly billing = billingTypes;
  protected readonly client = resource({ params: () => this.id(), loader: ({ params }) => this.api.client(params) });
  protected readonly projects = resource({ params: () => this.id(), loader: ({ params }) => this.api.projects({ clientId: params, pageSize: 100 }) });
  protected readonly invoices = resource({ params: () => this.id(), loader: ({ params }) => this.api.invoices({ clientId: params, pageSize: 5 }) });
  protected readonly payments = resource({ params: () => this.id(), loader: ({ params }) => this.api.payments({ clientId: params, pageSize: 5 }) });
  protected readonly error = signal('');

  protected whatsApp(phone: string) { return whatsAppLink(phone, ''); }

  protected async remove() {
    try {
      await this.api.deleteClient(this.id());
      await this.router.navigate(['/clients']);
    } catch (error) {
      this.error.set(describe(error));
    }
  }
}
