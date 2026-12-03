import { Component, inject, resource } from '@angular/core';
import { Api } from '../../core/api';
import { IstPipe } from '../../core/format';
import { AuditEntry } from '../../core/models';
import { PagedList } from '../../core/paged';
import { ErrorNote, Header } from '../../shared/ui';

@Component({
  imports: [Header, ErrorNote, IstPipe],
  template: `
    <app-header heading="Activity log" back="/settings" />
    @if (check.hasValue()) {
      @if (check.value().intact) {
        <p class="mb-3 rounded-xl bg-emerald-50 px-4 py-3 text-sm text-emerald-900">All {{ check.value().entries }} entries pass the integrity check.</p>
      } @else {
        <p role="alert" class="mb-3 rounded-xl bg-red-50 px-4 py-3 text-sm text-red-900">The log fails its integrity check at entry {{ check.value().brokenAt }}. Records may have been altered.</p>
      }
    }
    <app-error [message]="list.error()" />
    <ul class="list">
      @for (e of list.items(); track e.sequence) {
        <li class="border-b border-line px-4 py-3 last:border-b-0">
          <details>
            <summary class="cursor-pointer">
              <b>{{ title(e) }}</b>
              <span class="block text-sm text-muted">{{ e.occurredAt | ist }} · {{ who[e.actorType] }}</span>
            </summary>
            <pre class="mt-2 overflow-x-auto text-xs whitespace-pre-wrap break-all text-muted">@if (e.before) {Before {{ e.before }}
}After {{ e.after }}</pre>
          </details>
        </li>
      }
    </ul>
    @if (list.items().length < list.total()) {
      <button class="btn-quiet mt-3 w-full" (click)="list.more()" [disabled]="list.loading()">Load more</button>
    }`,
})
export class Activity {
  private readonly api = inject(Api);
  protected readonly who = { user: 'You', client: 'Client, through a link', system: 'System' };
  protected readonly check = resource({ loader: () => this.api.auditCheck() });
  protected readonly list = new PagedList<AuditEntry>((page) => this.api.audit({ page }));

  constructor() { this.list.reload(); }

  protected title(entry: AuditEntry) {
    const text = entry.action.replaceAll('_', ' ').replace('.', ' ');
    return text[0].toUpperCase() + text.slice(1);
  }
}
