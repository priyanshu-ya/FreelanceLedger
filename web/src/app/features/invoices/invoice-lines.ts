import { Component, input } from '@angular/core';
import { InrPipe } from '../../core/format';
import { Line } from '../../core/models';

export interface LineBlock {
  lines: Line[]; subtotal: number; taxLabel: string | null; taxRate: number | null; taxAmount: number; total: number; notes: string | null;
}

@Component({
  selector: 'app-invoice-lines',
  imports: [InrPipe],
  template: `
    @let i = invoice();
    <div class="card">
      <ul class="divide-y divide-line">
        @for (line of i.lines; track $index) {
          <li class="flex justify-between gap-3 py-2 first:pt-0">
            <span class="min-w-0"><span class="block break-words">{{ line.description }}</span><span class="text-sm text-muted">{{ line.quantity }} × {{ line.rate | inr }}</span></span>
            <b class="whitespace-nowrap">{{ line.amount | inr }}</b>
          </li>
        }
      </ul>
      <dl class="mt-2 space-y-1 border-t border-line pt-2">
        @if (i.taxRate !== null) {
          <div class="flex justify-between text-muted"><dt>Subtotal</dt><dd>{{ i.subtotal | inr }}</dd></div>
          <div class="flex justify-between text-muted"><dt>{{ i.taxLabel }} ({{ i.taxRate }}%)</dt><dd>{{ i.taxAmount | inr }}</dd></div>
        }
        <div class="flex justify-between font-semibold"><dt>Total</dt><dd>{{ i.total | inr }}</dd></div>
      </dl>
      @if (i.notes) { <p class="mt-3 text-sm whitespace-pre-line text-muted">{{ i.notes }}</p> }
    </div>`,
})
export class InvoiceLines {
  readonly invoice = input.required<LineBlock>();
}
