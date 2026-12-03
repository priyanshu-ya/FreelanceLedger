import { Component, computed, inject, resource } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../../core/api';
import { DayPipe, InrPipe } from '../../core/format';
import { Header, StatusChip } from '../../shared/ui';
import { ReceivedChart } from './received-chart';

const hourInIndia = new Intl.DateTimeFormat('en-GB', { hour: '2-digit', hourCycle: 'h23', timeZone: 'Asia/Kolkata' });

@Component({
  imports: [RouterLink, Header, StatusChip, ReceivedChart, InrPipe, DayPipe],
  template: `
    <app-header heading="Home" [kicker]="greeting()"><a routerLink="/settings" class="btn-quiet lg:hidden">Settings</a></app-header>
    @if (profile.hasValue() && !profile.value().businessName && !profile.value().displayName) {
      <a routerLink="/settings" class="mb-4 flex items-center justify-between gap-3 rounded-3xl bg-pop px-5 py-4">
        <span><b>Add your name first.</b><span class="block text-sm">It appears on every invoice.</span></span>
        <span class="text-xl" aria-hidden="true">→</span>
      </a>
    }

    <div class="grid gap-4 lg:grid-cols-[minmax(0,1.6fr)_minmax(0,1fr)] lg:items-start">
      <div class="flex min-w-0 flex-col gap-4">
        @if (summary.hasValue()) {
          @let d = summary.value();
          <section class="hero" aria-label="This month">
            <p class="text-sm font-medium text-muted">Received this month</p>
            <p class="figure-xl mt-1">{{ d.thisMonth.received | inr }}</p>
            <div class="mt-5 h-2 overflow-hidden rounded-full bg-white/15" aria-hidden="true">
              <div class="h-full rounded-full bg-pop" [style.width.%]="share()"></div>
            </div>
            <p class="mt-2 text-sm text-muted">{{ d.thisMonth.confirmed | inr }} confirmed by clients</p>
          </section>
          <div class="grid grid-cols-2 gap-3">
            <a routerLink="/invoices" [queryParams]="{ status: 'pending' }" class="card block min-w-0 transition hover:-translate-y-0.5 motion-reduce:transform-none">
              <span class="flex items-center gap-2 text-sm font-semibold"><i class="size-2 rounded-full bg-accent"></i>Pending</span>
              <b class="mt-2 block truncate font-display text-2xl tracking-tight">{{ d.pending.amount | inr }}</b>
              <span class="text-xs text-muted">{{ d.pending.count }} {{ d.pending.count === 1 ? 'invoice' : 'invoices' }}, not yet due</span>
            </a>
            <a routerLink="/invoices" [queryParams]="{ status: 'overdue' }" class="card block min-w-0 transition hover:-translate-y-0.5 motion-reduce:transform-none">
              <span class="flex items-center gap-2 text-sm font-semibold"><i class="size-2 rounded-full bg-coral"></i>Overdue</span>
              <b class="mt-2 block truncate font-display text-2xl tracking-tight" [class.text-red-700]="d.overdue.count">{{ d.overdue.amount | inr }}</b>
              <span class="text-xs text-muted">{{ d.overdue.count }} {{ d.overdue.count === 1 ? 'invoice' : 'invoices' }}, past due</span>
            </a>
          </div>
          <app-received-chart class="block" [months]="d.months" />
        } @else if (summary.error()) {
          <p class="card text-muted">Could not load. Check your connection.</p>
        } @else {
          <p class="card text-muted">Loading…</p>
        }
      </div>

      <div class="flex min-w-0 flex-col gap-4">
        <div class="grid grid-cols-3 gap-3 lg:grid-cols-1">
          @for (action of actions; track action.path) {
            <a [routerLink]="action.path" class="card flex min-w-0 flex-col items-center gap-2 px-2 py-4 text-center text-sm leading-tight font-semibold transition hover:border-accent/40 lg:flex-row lg:gap-3 lg:px-4 lg:text-left motion-reduce:transition-none">
              <span class="flex size-11 shrink-0 items-center justify-center rounded-2xl" [class]="action.tone">
                <svg viewBox="0 0 24 24" class="size-5" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path [attr.d]="action.icon" /></svg>
              </span>
              {{ action.label }}
            </a>
          }
        </div>

        <section>
          <h2 class="eyebrow mt-3 mb-2">Overdue invoices</h2>
          @if (overdue.hasValue()) {
            @if (overdue.value().items.length) {
              <div class="list">
                @for (invoice of overdue.value().items; track invoice.id) {
                  <a class="row" [routerLink]="['/invoices', invoice.id]">
                    <span class="min-w-0"><b class="block truncate">{{ invoice.clientName }}</b>
                      <span class="text-sm text-muted">{{ invoice.number }} · due {{ invoice.dueDate | day }}</span></span>
                    <span class="text-right"><b class="block">{{ invoice.balance | inr }}</b><app-status [status]="invoice.status" /></span>
                  </a>
                }
              </div>
            } @else {
              <p class="card text-muted">Nothing is overdue.</p>
            }
          }
        </section>
      </div>
    </div>`,
})
export class Home {
  private readonly api = inject(Api);
  protected readonly profile = resource({ loader: () => this.api.profile() });
  protected readonly summary = resource({ loader: () => this.api.dashboard() });
  protected readonly overdue = resource({ loader: () => this.api.invoices({ status: 'overdue', pageSize: 10 }) });

  protected readonly greeting = computed(() => {
    const hour = Number(hourInIndia.format(new Date()));
    const time = hour < 12 ? 'Good morning' : hour < 17 ? 'Good afternoon' : 'Good evening';
    const first = this.profile.hasValue() ? this.profile.value().displayName?.trim().split(/\s+/)[0] : '';
    return first ? `${time}, ${first}` : time;
  });

  /** How much of this month's money clients have confirmed, as a percentage. */
  protected readonly share = computed(() => {
    const month = this.summary.hasValue() ? this.summary.value().thisMonth : undefined;
    return month?.received ? Math.min(100, (month.confirmed / month.received) * 100) : 0;
  });

  protected readonly actions = [
    { path: '/invoices/new', label: 'New invoice', tone: 'bg-accent-soft text-accent', icon: 'M6 3.5h12v17l-3-2-3 2-3-2-3 2zM12 7.5v6M9 10.5h6' },
    { path: '/clients/new', label: 'New client', tone: 'bg-orange-100 text-orange-800', icon: 'M10 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8ZM3 20a7 7 0 0 1 14 0M19 8v6M16 11h6' },
    { path: '/reports', label: 'Income statements', tone: 'bg-lime-100 text-lime-800', icon: 'M5 20V10M12 20V4M19 20v-7' },
  ];
}
