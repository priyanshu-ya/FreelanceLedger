import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { DayPipe, InrPipe } from '../../core/format';
import { PaymentSummary, paymentModes } from '../../core/models';
import { Avatar } from '../../shared/avatar';
import { PaymentBadge } from './payment-badge';

@Component({
  selector: 'app-payment-rows',
  imports: [RouterLink, PaymentBadge, Avatar, InrPipe, DayPipe],
  template: `
    <div class="list">
      @for (p of payments(); track p.id) {
        <a class="row" [routerLink]="['/payments', p.id]">
          <span class="flex min-w-0 items-center gap-3"><app-avatar [name]="p.clientName" />
            <span class="min-w-0"><b class="block truncate">{{ p.clientName }}</b>
              <span class="text-sm text-muted">{{ p.paidOn | day }} · {{ modes[p.mode] }}@if (p.invoiceNumber) { · {{ p.invoiceNumber }} }</span></span></span>
          <span class="text-right"><b class="block" [class.line-through]="p.state === 'void'">{{ p.amount | inr }}</b><app-payment-badge [state]="p.state" /></span>
        </a>
      }
    </div>`,
})
export class PaymentRows {
  readonly payments = input.required<PaymentSummary[]>();
  protected readonly modes = paymentModes;
}
