import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../../core/api';
import { DayPipe, InrPipe } from '../../core/format';
import { Project, billingTypes, projectStatuses } from '../../core/models';
import { PagedList } from '../../core/paged';
import { Avatar } from '../../shared/avatar';
import { ErrorNote, Header } from '../../shared/ui';

@Component({
  imports: [RouterLink, Header, ErrorNote, Avatar, InrPipe, DayPipe],
  template: `
    <app-header heading="Projects"><a routerLink="new" class="btn-primary">Add</a></app-header>
    <div class="mb-3 grid grid-cols-[1fr_auto] gap-2">
      <input class="input min-w-0" type="search" placeholder="Search by title" aria-label="Search projects" (input)="set(search, $any($event.target).value)" />
      <select class="input w-36" aria-label="Project status" (change)="set(status, $any($event.target).value)">
        <option value="">Any status</option>
        @for (o of statusOptions; track o[0]) { <option [value]="o[0]">{{ o[1] }}</option> }
      </select>
    </div>
    <app-error [message]="list.error()" />
    @if (list.items().length) {
      <div class="list">
        @for (p of list.items(); track p.id) {
          <a class="row" [routerLink]="p.id">
            <span class="flex min-w-0 items-center gap-3"><app-avatar [name]="p.title" />
              <span class="min-w-0"><b class="block truncate">{{ p.title }}</b>
                <span class="text-sm text-muted">{{ p.clientName }} · {{ statuses[p.status] }}@if (p.deadline) { · due {{ p.deadline | day }} }</span></span></span>
            <span class="text-right"><b class="block">{{ p.totalAmount | inr }}</b><span class="text-xs text-muted">{{ billing[p.billingType] }}</span></span>
          </a>
        }
      </div>
    } @else if (!list.loading() && !list.error()) {
      <p class="card text-muted">{{ search() || status() ? 'No project matches.' : 'No projects yet.' }}</p>
    }
    @if (list.items().length < list.total()) {
      <button class="btn-quiet mt-3 w-full" (click)="list.more()" [disabled]="list.loading()">Load more</button>
    }`,
})
export class ProjectList {
  private readonly api = inject(Api);
  protected readonly billing = billingTypes;
  protected readonly statuses = projectStatuses;
  protected readonly statusOptions = Object.entries(projectStatuses);
  protected readonly search = signal('');
  protected readonly status = signal('');
  protected readonly list = new PagedList<Project>((page) =>
    this.api.projects({ page, search: this.search(), status: this.status() }));

  constructor() { this.list.reload(); }

  protected set(filter: { set(value: string): void }, value: string) {
    filter.set(value);
    this.list.items.set([]);
    this.list.reload();
  }
}
