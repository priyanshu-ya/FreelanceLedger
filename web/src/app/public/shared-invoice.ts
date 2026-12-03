import { Component, inject, resource } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { Api } from '../core/api';
import { DayPipe, InrPipe } from '../core/format';
import { InvoiceLines } from '../features/invoices/invoice-lines';
import { StatusChip } from '../shared/ui';

@Component({
  imports: [StatusChip, InvoiceLines, InrPipe, DayPipe],
  template: `
    <main class="mx-auto max-w-lg px-4 py-8">
      @if (invoice.hasValue()) {
        @let i = invoice.value();
        <p class="eyebrow">Invoice {{ i.number }}</p>
        <h1 class="text-2xl font-semibold">{{ i.seller.name }}</h1>
        <p class="text-sm whitespace-pre-line text-muted">{{ i.seller.address }}</p>
        @if (i.seller.pan) { <p class="text-sm text-muted">PAN {{ i.seller.pan }}</p> }
        @if (i.seller.gstin) { <p class="text-sm text-muted">GSTIN {{ i.seller.gstin }}</p> }
        <div class="card my-4">
          <div class="flex items-start justify-between"><p class="figure-xl">{{ i.balance | inr }}</p><app-status [status]="i.status" /></div>
          <p class="text-sm text-muted">Balance due from {{ i.clientName }}</p>
          <p class="text-sm text-muted">Issued {{ i.issueDate | day }} · due {{ i.dueDate | day }}</p>
        </div>
        <app-invoice-lines [invoice]="i" />
        @if (i.status !== 'void' && (i.seller.upiId || i.seller.bankDetails)) {
          <div class="card mt-3">
            <p class="eyebrow">Payment details</p>
            @if (i.seller.upiId) { <p class="break-all">UPI {{ i.seller.upiId }}</p> }
            <p class="whitespace-pre-line">{{ i.seller.bankDetails }}</p>
          </div>
        }
        <a class="btn-primary mt-4 w-full" [href]="'/api/v1/public/invoices/' + token() + '/pdf'">Download PDF</a>
      } @else if (invoice.isLoading()) {
        <p class="text-muted">Loading…</p>
      } @else {
        <h1 class="text-2xl font-semibold">This link is not available</h1>
        <p class="mt-2 text-muted">It may have expired or been replaced. Ask the sender for a new one.</p>
      }
    </main>`,
})
export class SharedInvoicePage {
  private readonly api = inject(Api);
  protected readonly token = toSignal(inject(ActivatedRoute).fragment);
  protected readonly invoice = resource({
    params: () => this.token() || undefined,
    loader: ({ params }) => this.api.sharedInvoice(params),
  });
}
