import { Component, computed, input } from '@angular/core';
import { PaymentState } from '../../core/models';

const badges: Record<PaymentState, [string, string]> = {
  confirmed: ['✓ Confirmed by client', 'bg-emerald-100 text-emerald-800'],
  unconfirmed: ['Not confirmed', 'bg-stone-100 text-stone-600'],
  void: ['Void', 'bg-red-100 text-red-800'],
};

@Component({
  selector: 'app-payment-badge',
  template: `<span class="inline-block rounded-full px-2.5 py-0.5 text-xs font-medium whitespace-nowrap" [class]="badge()[1]">{{ badge()[0] }}</span>`,
})
export class PaymentBadge {
  readonly state = input.required<PaymentState>();
  protected readonly badge = computed(() => badges[this.state()]);
}
