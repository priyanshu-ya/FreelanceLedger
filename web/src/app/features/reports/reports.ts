import { Component, computed, inject, resource, signal } from '@angular/core';
import { Api } from '../../core/api';
import { describe } from '../../core/errors';
import { DayPipe, InrPipe, saveFile, todayInIndia } from '../../core/format';
import { paymentModes } from '../../core/models';
import { ErrorNote, Header } from '../../shared/ui';
import { recentMonths, recentYears } from './periods';

type Kind = 'month' | 'fy';

@Component({
  imports: [Header, ErrorNote, InrPipe, DayPipe],
  template: `
    <app-header heading="Income statements" back="/" />

    <div class="grid grid-cols-2 gap-2">
      @for (k of kinds; track k[0]) {
        <button type="button" [class]="kind() === k[0] ? 'btn bg-ink text-white' : 'btn-quiet'"
          [attr.aria-pressed]="kind() === k[0]" (click)="kind.set(k[0])">{{ k[1] }}</button>
      }
    </div>
    <label class="field mt-3">Period
      <select class="input" (change)="choose($any($event.target).value)">
        @for (c of choices(); track c.key) { <option [value]="c.key" [selected]="c.key === key()">{{ c.label }}</option> }
      </select>
    </label>

    <app-error [message]="error()" />

    @if (statement.hasValue()) {
      @let s = statement.value();
      <section class="hero mt-4">
        <p class="text-sm text-muted">Money received, {{ s.period.from | day }} to {{ s.period.to | day }}</p>
        <p class="figure-xl mt-1">{{ s.totals.amount | inr }}</p>
        <dl class="mt-3 grid grid-cols-[1fr_auto] gap-y-1 text-sm">
          <dt class="text-muted">Payments</dt><dd class="text-right">{{ s.totals.count }}</dd>
          <dt class="text-muted">TDS deducted by clients</dt><dd class="text-right">{{ s.totals.tds | inr }}</dd>
          <dt class="text-muted">Gross income</dt><dd class="text-right font-semibold">{{ s.totals.gross | inr }}</dd>
          <dt class="text-muted">Confirmed by clients ({{ s.totals.confirmedCount }} of {{ s.totals.count }})</dt>
          <dd class="text-right">{{ s.totals.confirmedAmount | inr }}</dd>
        </dl>
        @if (s.voidedReceipts.length) {
          <p class="mt-2 text-sm text-muted">{{ s.voidedReceipts.length }} voided, not counted: {{ s.voidedReceipts.join(', ') }}</p>
        }
      </section>

      <div class="mt-3 grid grid-cols-2 gap-3">
        <button type="button" class="btn-primary" (click)="download('pdf')" [disabled]="busy()">Download PDF</button>
        <button type="button" class="btn-quiet" (click)="download('csv')" [disabled]="busy()">Download CSV</button>
      </div>

      @if (s.totals.count) {
        <h2 class="eyebrow mt-8 mb-2">By payment mode</h2>
        <div class="list">
          @for (m of s.byMode; track m.mode) {
            @if (m.totals.count) {
              <div class="row">
                <span><b class="block">{{ modes[m.mode] }}</b><span class="text-sm text-muted">{{ m.totals.count }} received</span></span>
                <span class="text-right"><b class="block">{{ m.totals.amount | inr }}</b><span class="text-sm text-muted">{{ m.totals.confirmedAmount | inr }} confirmed</span></span>
              </div>
            }
          }
        </div>
        @if (s.byMonth.length > 1) {
          <h2 class="eyebrow mt-8 mb-2">By month</h2>
          <div class="list">
            @for (m of s.byMonth; track m.month) {
              @if (m.totals.count) {
                <div class="row">
                  <span><b class="block">{{ m.title }}</b><span class="text-sm text-muted">{{ m.totals.count }} received</span></span>
                  <span class="text-right"><b class="block">{{ m.totals.amount | inr }}</b><span class="text-sm text-muted">{{ m.totals.confirmedAmount | inr }} confirmed</span></span>
                </div>
              }
            }
          </div>
        }
        <h2 class="eyebrow mt-8 mb-2">Payments</h2>
        <ul class="list">
          @for (r of s.rows; track r.receiptNumber) {
            <li class="flex justify-between gap-3 border-b border-line px-4 py-3 last:border-b-0">
              <span class="min-w-0"><b class="block truncate">{{ r.clientName }}</b>
                <span class="block text-sm text-muted">{{ r.paidOn | day }} · {{ modes[r.mode] }} · {{ r.receiptNumber }}</span></span>
              <span class="text-right"><b class="block">{{ r.amount | inr }}</b><span class="text-sm text-muted">{{ r.confirmedAt ? 'Confirmed' : 'Not confirmed' }}</span></span>
            </li>
          }
        </ul>
      } @else {
        <p class="card mt-3 text-muted">No payments were received in this period.</p>
      }
    } @else if (statement.error()) {
      <p class="card mt-4 text-muted">Could not load. Check your connection.</p>
    } @else {
      <p class="card mt-4 text-muted">Loading…</p>
    }`,
})
export class Reports {
  private readonly api = inject(Api);
  protected readonly modes = paymentModes;
  protected readonly kinds: [Kind, string][] = [['month', 'Month'], ['fy', 'Financial year']];
  private readonly months = recentMonths(todayInIndia());
  private readonly years = recentYears(todayInIndia());

  protected readonly kind = signal<Kind>('month');
  private readonly month = signal(this.months[0].key);
  private readonly year = signal(this.years[0].key);
  protected readonly choices = computed(() => (this.kind() === 'month' ? this.months : this.years));
  protected readonly key = computed(() => (this.kind() === 'month' ? this.month() : this.year()));
  private readonly period = computed(() => ({ [this.kind()]: this.key() }));

  protected readonly statement = resource({ params: () => this.period(), loader: ({ params }) => this.api.income(params) });
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected choose(key: string) {
    (this.kind() === 'month' ? this.month : this.year).set(key);
  }

  protected async download(format: 'pdf' | 'csv') {
    const period = this.period();
    const name = `income-${this.key()}.${format}`;
    this.busy.set(true);
    this.error.set('');
    try {
      saveFile(await this.api.incomeFile(period, format), name);
    } catch (e) {
      this.error.set(describe(e));
    } finally {
      this.busy.set(false);
    }
  }
}
