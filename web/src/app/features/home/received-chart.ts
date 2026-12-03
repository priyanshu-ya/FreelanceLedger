import { Component, computed, input, signal } from '@angular/core';
import { InrPipe } from '../../core/format';
import { MonthReceived } from '../../core/models';
import { axisTop, shortRupees } from './chart-scale';

const short = new Intl.DateTimeFormat('en-IN', { month: 'short', timeZone: 'UTC' });
const long = new Intl.DateTimeFormat('en-IN', { month: 'long', year: 'numeric', timeZone: 'UTC' });

/** Money received per month, stacked into confirmed (bottom) and not yet confirmed (top). */
@Component({
  selector: 'app-received-chart',
  imports: [InrPipe],
  template: `
    <figure class="card">
      <figcaption>
        <b class="block">Received, last {{ bars().length }} months</b>
        <span class="mt-1 flex flex-wrap gap-x-4 text-xs text-muted">
          <span class="flex items-center gap-1.5"><i class="size-2.5 rounded-sm bg-accent"></i>Confirmed by client</span>
          <span class="flex items-center gap-1.5"><i class="size-2.5 rounded-sm bg-unconfirmed"></i>Not confirmed</span>
        </span>
      </figcaption>

      <div class="mt-6 flex gap-2">
        <div class="relative h-40 w-10 shrink-0 text-right text-[11px] text-muted tabular-nums" aria-hidden="true">
          @for (line of lines(); track line.at) {
            <span class="absolute right-0 translate-y-1/2 leading-none" [style.bottom.%]="line.at">{{ line.label }}</span>
          }
        </div>
        <div class="min-w-0 flex-1">
          <div class="relative h-40">
            @for (line of lines(); track line.at) {
              <div class="absolute inset-x-0 border-t border-line" [style.bottom.%]="line.at"></div>
            }
            <div class="absolute inset-0 flex">
              @for (bar of bars(); track bar.month; let i = $index) {
                <button type="button" class="relative flex h-full min-w-0 flex-1 cursor-pointer items-end justify-center rounded-md"
                  [class.bg-stone-100/70]="active() === i" [attr.aria-label]="bar.spoken"
                  (pointerenter)="active.set(i)" (pointerleave)="active.set(null)" (focus)="active.set(i)" (blur)="active.set(null)"
                  (click)="active.set(i)">
                  <span class="relative flex w-6 max-w-[70%] flex-col-reverse gap-0.5" [style.height.%]="bar.height">
                    @if (bar.confirmed) {
                      <span class="min-h-0.5 basis-0 bg-accent" [style.flex-grow]="bar.confirmed" [class.rounded-t]="!bar.other"></span>
                    }
                    @if (bar.other) {
                      <span class="min-h-0.5 basis-0 rounded-t bg-unconfirmed" [style.flex-grow]="bar.other"></span>
                    }
                    @if (bar.labelled && active() === null) {
                      <span class="absolute bottom-full left-1/2 mb-1 -translate-x-1/2 text-[11px] font-medium whitespace-nowrap" aria-hidden="true">{{ bar.cap }}</span>
                    }
                  </span>
                </button>
              }
            </div>
            @if (shown(); as tip) {
              <div class="pointer-events-none absolute -top-5 z-10 rounded-xl border border-line bg-white px-3 py-2 text-xs whitespace-nowrap shadow-lg"
                [style.left.%]="tip.left" [style.transform]="'translateX(-' + tip.left + '%)'" aria-hidden="true">
                <span class="block text-muted">{{ tip.bar.title }}</span>
                <b class="block text-sm">{{ tip.bar.received | inr }}</b>
                <span class="flex items-center gap-1.5"><i class="h-0.5 w-3 bg-accent"></i><b>{{ tip.bar.confirmed | inr }}</b> <span class="text-muted">confirmed</span></span>
                <span class="flex items-center gap-1.5"><i class="h-0.5 w-3 bg-unconfirmed"></i><b>{{ tip.bar.other | inr }}</b> <span class="text-muted">not confirmed</span></span>
              </div>
            }
          </div>
          <div class="mt-1.5 flex text-xs text-muted" aria-hidden="true">
            @for (bar of bars(); track bar.month) { <span class="flex-1 text-center">{{ bar.label }}</span> }
          </div>
        </div>
      </div>

      <details class="mt-2">
        <summary class="flex min-h-11 cursor-pointer items-center text-sm font-medium text-accent">Show as table</summary>
        <table class="w-full text-right text-sm tabular-nums">
          <thead class="text-xs text-muted">
            <tr><th class="py-1 text-left font-medium">Month</th><th class="font-medium">Received</th><th class="font-medium">Confirmed</th></tr>
          </thead>
          <tbody>
            @for (bar of bars(); track bar.month) {
              <tr class="border-t border-line"><th class="py-1.5 text-left font-normal">{{ bar.title }}</th><td>{{ bar.received | inr }}</td><td>{{ bar.confirmed | inr }}</td></tr>
            }
          </tbody>
        </table>
      </details>
    </figure>`,
})
export class ReceivedChart {
  readonly months = input.required<MonthReceived[]>();
  protected readonly active = signal<number | null>(null);

  private readonly top = computed(() => axisTop(Math.max(0, ...this.months().map((m) => m.received))));
  protected readonly lines = computed(() => [0, 50, 100].map((at) => ({ at, label: shortRupees((this.top() * at) / 100) })));

  protected readonly bars = computed(() => {
    const months = this.months();
    const largest = Math.max(0, ...months.map((m) => m.received));
    return months.map((m, i) => {
      const date = new Date(m.month + '-01T00:00:00Z');
      const other = Math.round((m.received - m.confirmed) * 100) / 100;
      return {
        ...m,
        other,
        height: (m.received / this.top()) * 100,
        label: short.format(date),
        title: long.format(date),
        cap: shortRupees(m.received),
        // Only the tallest bar and the current month carry a number; the rest are in the tooltip and table.
        labelled: m.received > 0 && (i === months.length - 1 || m.received === largest),
        spoken: `${long.format(date)}: received ${m.received} rupees, ${m.confirmed} confirmed`,
      };
    });
  });

  /** The tooltip slides from left-aligned to right-aligned across the plot, so it never leaves the card. */
  protected readonly shown = computed(() => {
    const i = this.active();
    const bars = this.bars();
    return i === null || !bars[i] ? null : { bar: bars[i], left: (i / (bars.length - 1)) * 100 };
  });
}
