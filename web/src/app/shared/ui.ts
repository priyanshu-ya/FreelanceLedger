import { Component, computed, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { InvoiceStatus, invoiceStatuses } from '../core/models';

@Component({
  selector: 'app-header',
  imports: [RouterLink],
  template: `
    <header class="mb-6 flex items-center gap-3">
      @if (back()) {
        <a [routerLink]="back()" class="flex size-11 shrink-0 items-center justify-center rounded-full border border-line bg-white pb-1 text-2xl text-muted shadow-xs hover:text-ink" aria-label="Back">‹</a>
      }
      <div class="min-w-0 flex-1">
        @if (kicker()) { <p class="truncate text-sm font-medium text-muted">{{ kicker() }}</p> }
        <h1 class="truncate text-3xl font-bold tracking-tight">{{ heading() }}</h1>
      </div>
      <ng-content />
    </header>`,
})
export class Header {
  readonly heading = input.required<string>();
  readonly back = input<string>();
  readonly kicker = input<string>();
}

const tones: Record<InvoiceStatus, string> = {
  draft: 'bg-stone-100 text-stone-700',
  sent: 'bg-accent-soft text-accent',
  partial: 'bg-amber-100 text-amber-800',
  paid: 'bg-emerald-100 text-emerald-800',
  overdue: 'bg-red-100 text-red-800',
  void: 'bg-stone-100 text-stone-500 line-through',
};

@Component({
  selector: 'app-status',
  template: `<span class="inline-flex items-center gap-1.5 rounded-full px-2.5 py-0.5 text-xs font-semibold whitespace-nowrap before:size-1.5 before:rounded-full before:bg-current" [class]="tone()">{{ label() }}</span>`,
})
export class StatusChip {
  readonly status = input.required<InvoiceStatus>();
  protected readonly tone = computed(() => tones[this.status()]);
  protected readonly label = computed(() => invoiceStatuses[this.status()]);
}

@Component({
  selector: 'app-error',
  template: `@if (message()) { <p role="alert" class="my-3 rounded-2xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-800">{{ message() }}</p> }`,
})
export class ErrorNote {
  readonly message = input('');
}

/** Destructive actions need a second tap. */
@Component({
  selector: 'app-confirm',
  template: `
    @if (armed()) {
      <div class="flex gap-2">
        <button type="button" class="btn-danger flex-1" (click)="armed.set(false); confirmed.emit()">Yes, {{ label().toLowerCase() }}</button>
        <button type="button" class="btn-quiet" (click)="armed.set(false)">Keep</button>
      </div>
    } @else {
      <button type="button" class="btn-danger w-full" (click)="armed.set(true)">{{ label() }}</button>
    }`,
})
export class ConfirmButton {
  readonly label = input.required<string>();
  readonly confirmed = output<void>();
  protected readonly armed = signal(false);
}
