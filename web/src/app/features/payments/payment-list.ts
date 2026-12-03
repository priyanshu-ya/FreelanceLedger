import { Component, computed, inject, resource, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { Api } from '../../core/api';
import { PaymentSummary } from '../../core/models';
import { PagedList } from '../../core/paged';
import { ErrorNote, Header } from '../../shared/ui';
import { PaymentRows } from './payment-rows';

@Component({
  imports: [Header, ErrorNote, PaymentRows],
  template: `
    <app-header heading="Payments" />
    <details class="card mb-3" [open]="!!clientId()">
      <summary class="cursor-pointer text-sm font-medium">Filter{{ filtered() ? ' (on)' : '' }}</summary>
      <div class="mt-3 flex flex-col gap-3">
        <label class="field">Client
          <select class="input" (change)="set(clientId, $any($event.target).value)">
            <option value="" [selected]="!clientId()">All clients</option>
            @for (c of clients.hasValue() ? clients.value() : []; track c.id) { <option [value]="c.id" [selected]="c.id === clientId()">{{ c.name }}</option> }
          </select>
        </label>
        <div class="grid grid-cols-2 gap-3">
          <label class="field">From <input class="input" type="date" [value]="from()" (change)="set(from, $any($event.target).value)" /></label>
          <label class="field">To <input class="input" type="date" [value]="to()" (change)="set(to, $any($event.target).value)" /></label>
        </div>
        @if (filtered()) { <button type="button" class="btn-quiet" (click)="clear()">Clear filter</button> }
      </div>
    </details>
    <app-error [message]="list.error()" />
    @if (list.items().length) {
      <app-payment-rows [payments]="list.items()" />
    } @else if (!list.loading() && !list.error()) {
      <p class="card text-muted">{{ filtered() ? 'No payments match this filter.' : 'No payments yet. Tap “Add payment” when money comes in.' }}</p>
    }
    @if (list.items().length < list.total()) {
      <button class="btn-quiet mt-3 w-full" (click)="list.more()" [disabled]="list.loading()">Load more</button>
    }`,
})
export class PaymentList {
  private readonly api = inject(Api);
  /** A client page links here with that client chosen. */
  protected readonly clientId = signal(inject(ActivatedRoute).snapshot.queryParamMap.get('clientId') ?? '');
  protected readonly from = signal('');
  protected readonly to = signal('');
  protected readonly filtered = computed(() => !!(this.clientId() || this.from() || this.to()));
  protected readonly clients = resource({ loader: () => this.api.allClients() });
  protected readonly list = new PagedList<PaymentSummary>((page) =>
    this.api.payments({ page, clientId: this.clientId(), from: this.from(), to: this.to() }));

  constructor() { this.list.reload(); }

  protected set(filter: { set(value: string): void }, value: string) {
    filter.set(value);
    this.restart();
  }

  protected clear() {
    this.clientId.set('');
    this.from.set('');
    this.to.set('');
    this.restart();
  }

  private restart() {
    this.list.items.set([]);
    this.list.reload();
  }
}
