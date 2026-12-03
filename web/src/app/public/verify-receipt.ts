import { Component, inject, resource } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { Api } from '../core/api';
import { DayPipe, InrPipe, IstPipe } from '../core/format';
import { paymentModes } from '../core/models';

@Component({
  imports: [InrPipe, DayPipe, IstPipe],
  template: `
    <main class="mx-auto max-w-md px-5 py-10">
      <p class="eyebrow">Receipt check</p>
      @if (receipt.hasValue()) {
        @let r = receipt.value();
        <h1 class="text-2xl font-semibold">{{ r.receiptNumber }}</h1>
        @if (r.isVoid) {
          <p class="mt-3 rounded-xl bg-red-100 px-4 py-3 font-medium text-red-900">This receipt has been voided ({{ r.voidedAt! | ist }}). Do not rely on it.</p>
        } @else if (r.confirmedAt) {
          <p class="mt-3 rounded-xl bg-emerald-100 px-4 py-3 font-medium text-emerald-900">✓ On record. Confirmed by client on {{ r.confirmedAt | ist }}.</p>
        } @else {
          <p class="mt-3 rounded-xl bg-stone-200 px-4 py-3 font-medium">On record. Not confirmed by the client.</p>
        }
        <dl class="card mt-4 grid grid-cols-[auto_1fr] gap-x-4 gap-y-2">
          <dt class="text-muted">Amount</dt><dd class="text-right font-semibold">{{ r.amount | inr }}</dd>
          <dt class="text-muted">Date</dt><dd class="text-right">{{ r.paidOn | day }}</dd>
          <dt class="text-muted">Mode</dt><dd class="text-right">{{ modes[r.mode] }}</dd>
          <dt class="text-muted">Received by</dt><dd class="text-right">{{ r.sellerName }}</dd>
          <dt class="text-muted">Received from</dt><dd class="text-right">{{ r.clientName }}</dd>
          @if (r.tdsAmount) { <dt class="text-muted">TDS</dt><dd class="text-right">{{ r.tdsAmount | inr }}</dd> }
          <dt class="text-muted">Revision</dt><dd class="text-right">{{ r.revision }}</dd>
        </dl>
        <p class="mt-4 text-sm text-muted">Compare these with the document you were given. This page shows the record held by FreelanceLedger; it is not proof of anyone's identity.</p>
      } @else if (receipt.isLoading()) {
        <p class="text-muted">Checking…</p>
      } @else {
        <h1 class="text-2xl font-semibold">No receipt found</h1>
        <p class="mt-2 text-muted">This code does not match any receipt.</p>
      }
    </main>`,
})
export class VerifyReceiptPage {
  private readonly api = inject(Api);
  protected readonly modes = paymentModes;
  private readonly code = toSignal(inject(ActivatedRoute).fragment);
  protected readonly receipt = resource({ params: () => this.code() || undefined, loader: ({ params }) => this.api.verifyReceipt(params) });
}
