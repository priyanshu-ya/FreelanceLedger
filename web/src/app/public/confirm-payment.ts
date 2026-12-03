import { Component, inject, resource, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { Api } from '../core/api';
import { describe } from '../core/errors';
import { DayPipe, InrPipe, IstPipe } from '../core/format';
import { paymentModes } from '../core/models';
import { ErrorNote } from '../shared/ui';

@Component({
  imports: [ErrorNote, InrPipe, DayPipe, IstPipe],
  template: `
    <main class="mx-auto flex min-h-dvh max-w-md flex-col justify-center px-5 py-8">
      @if (view.hasValue()) {
        @let p = view.value();
        <p class="eyebrow">Receipt {{ p.receiptNumber }}</p>
        <h1 class="mt-1 text-xl"><b>{{ p.sellerName }}</b> recorded a payment from <b>{{ p.clientName }}</b></h1>
        <div class="card my-5">
          <p class="text-4xl font-semibold">{{ p.amount | inr }}</p>
          <p class="text-muted">{{ modes[p.mode] }} on {{ p.paidOn | day }}</p>
          @if (p.for) { <p class="text-muted">{{ p.for }}</p> }
          @if (p.tdsAmount) { <p class="text-muted">plus TDS deducted {{ p.tdsAmount | inr }}</p> }
        </div>
        @if (p.confirmedAt) {
          <p role="status" class="rounded-xl bg-emerald-50 px-4 py-4 text-center font-medium text-emerald-900">✓ Confirmed on {{ p.confirmedAt | ist }}</p>
        } @else {
          <button class="btn-primary min-h-16 text-lg" (click)="confirm()" [disabled]="busy()">Confirm payment</button>
          <p class="mt-3 text-center text-sm text-muted">Confirm only if these details are right. The time, your network address and browser type are saved with your confirmation. If something is wrong, tell {{ p.sellerName }} instead.</p>
        }
        <app-error [message]="error()" />
      } @else if (view.isLoading()) {
        <p class="text-muted">Loading…</p>
      } @else {
        <h1 class="text-2xl font-semibold">This link is not available</h1>
        <p class="mt-2 text-muted">It may have expired or been replaced, or the payment was changed. Ask the sender for a new one.</p>
      }
    </main>`,
})
export class ConfirmPaymentPage {
  private readonly api = inject(Api);
  protected readonly modes = paymentModes;
  protected readonly token = toSignal(inject(ActivatedRoute).fragment);
  protected readonly view = resource({ params: () => this.token() || undefined, loader: ({ params }) => this.api.confirmation(params) });
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected async confirm() {
    this.busy.set(true);
    this.error.set('');
    try { this.view.set(await this.api.confirmPayment(this.token()!)); }
    catch (error) {
      this.error.set(describe(error));
      this.view.reload();
    } finally { this.busy.set(false); }
  }
}
