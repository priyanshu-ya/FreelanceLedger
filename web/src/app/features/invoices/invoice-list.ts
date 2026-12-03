import { Component, inject, resource, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Api } from '../../core/api';
import { DayPipe, InrPipe } from '../../core/format';
import { InvoiceStatus, InvoiceSummary, invoiceStatuses } from '../../core/models';
import { PagedList } from '../../core/paged';
import { Avatar } from '../../shared/avatar';
import { ErrorNote, Header, StatusChip } from '../../shared/ui';

type Filter = InvoiceStatus | 'pending' | '';

@Component({
  imports: [RouterLink, Header, ErrorNote, StatusChip, Avatar, InrPipe, DayPipe],
  template: `
    <app-header heading="Invoices"><a routerLink="new" class="btn-primary">Add</a></app-header>
    @if (clientId()) {
      <p class="card mb-3 flex items-center justify-between gap-3">
        <span class="min-w-0 truncate">Only {{ client.hasValue() ? client.value().name : 'one client' }}</span>
        <button type="button" class="btn-quiet" (click)="everyone()">Show all</button>
      </p>
    }
    <div class="-mx-4 mb-3 flex gap-2 overflow-x-auto px-4 pb-1">
      @for (f of filters; track f[0]) {
        <button type="button" class="min-h-11 cursor-pointer rounded-full border px-4 text-sm font-medium whitespace-nowrap"
          [class]="status() === f[0] ? 'border-ink bg-ink text-white' : 'border-line bg-white'"
          [attr.aria-pressed]="status() === f[0]" (click)="filter(f[0])">{{ f[1] }}</button>
      }
    </div>
    <app-error [message]="list.error()" />
    @if (list.items().length) {
      <div class="list">
        @for (i of list.items(); track i.id) {
          <a class="row" [routerLink]="i.id">
            <span class="flex min-w-0 items-center gap-3"><app-avatar [name]="i.clientName" />
              <span class="min-w-0"><b class="block truncate">{{ i.clientName }}</b>
                <span class="text-sm text-muted">{{ i.number ?? 'Draft' }} · {{ i.issueDate | day }}</span></span></span>
            <span class="text-right"><b class="block">{{ i.total | inr }}</b><app-status [status]="i.status" /></span>
          </a>
        }
      </div>
    } @else if (!list.loading() && !list.error()) {
      <p class="card text-muted">{{ status() ? 'No invoices with that status.' : 'No invoices yet.' }}</p>
    }
    @if (list.items().length < list.total()) {
      <button class="btn-quiet mt-3 w-full" (click)="list.more()" [disabled]="list.loading()">Load more</button>
    }`,
})
export class InvoiceList {
  private readonly api = inject(Api);
  protected readonly filters = [['', 'All'], ['pending', 'Pending'], ...Object.entries(invoiceStatuses)] as [Filter, string][];
  /** The dashboard and client pages link here with a filter already chosen. */
  private readonly query = inject(ActivatedRoute).snapshot.queryParamMap;
  private readonly wanted = this.query.get('status');
  protected readonly clientId = signal(this.query.get('clientId') ?? '');
  protected readonly client = resource({ params: () => this.clientId() || undefined, loader: ({ params }) => this.api.client(params) });
  protected readonly status = signal<Filter>(this.filters.find(([key]) => key === this.wanted)?.[0] ?? '');
  protected readonly list = new PagedList<InvoiceSummary>((page) => this.api.invoices({ page, status: this.status(), clientId: this.clientId() }));

  constructor() { this.list.reload(); }

  protected filter(status: Filter) {
    this.status.set(status);
    this.restart();
  }

  protected everyone() {
    this.clientId.set('');
    this.restart();
  }

  private restart() {
    this.list.items.set([]);
    this.list.reload();
  }
}
