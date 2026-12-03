import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../../core/api';
import { Client } from '../../core/models';
import { PagedList } from '../../core/paged';
import { Avatar } from '../../shared/avatar';
import { ErrorNote, Header } from '../../shared/ui';

@Component({
  imports: [RouterLink, Header, ErrorNote, Avatar],
  template: `
    <app-header heading="Clients"><a routerLink="new" class="btn-primary">Add</a></app-header>
    <input class="input mb-3" type="search" placeholder="Search by name" aria-label="Search clients" (input)="find($any($event.target).value)" />
    <app-error [message]="list.error()" />
    @if (list.items().length) {
      <div class="list">
        @for (client of list.items(); track client.id) {
          <a class="row" [routerLink]="client.id">
            <span class="flex min-w-0 items-center gap-3"><app-avatar [name]="client.name" />
              <span class="min-w-0"><b class="block truncate">{{ client.name }}</b>
                <span class="block truncate text-sm text-muted">{{ client.phone || client.email || 'No contact details' }}</span></span></span>
            <span class="text-muted">›</span>
          </a>
        }
      </div>
    } @else if (!list.loading() && !list.error()) {
      <p class="card text-muted">{{ search() ? 'No client matches that name.' : 'No clients yet. Add your first one.' }}</p>
    }
    @if (list.items().length < list.total()) {
      <button class="btn-quiet mt-3 w-full" (click)="list.more()" [disabled]="list.loading()">Load more</button>
    }`,
})
export class ClientList {
  private readonly api = inject(Api);
  protected readonly search = signal('');
  protected readonly list = new PagedList<Client>((page) => this.api.clients({ page, search: this.search() }));

  constructor() { this.list.reload(); }

  protected find(text: string) {
    this.search.set(text);
    this.list.reload();
  }
}
