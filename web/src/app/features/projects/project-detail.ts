import { Component, inject, input, resource, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Api } from '../../core/api';
import { describe } from '../../core/errors';
import { DayPipe, InrPipe } from '../../core/format';
import { Milestone, Project, billingTypes, projectStatuses } from '../../core/models';
import { ConfirmButton, ErrorNote, Header, StatusChip } from '../../shared/ui';

@Component({
  imports: [ReactiveFormsModule, RouterLink, Header, ErrorNote, ConfirmButton, StatusChip, InrPipe, DayPipe],
  template: `
    @if (project.hasValue()) {
      @let p = project.value();
      <app-header [heading]="p.title" back="/projects"><a routerLink="edit" class="btn-quiet">Edit</a></app-header>
      <div class="card">
        <p class="text-3xl font-semibold">{{ p.totalAmount | inr }}</p>
        <p class="text-muted">{{ billing[p.billingType] }} · {{ statuses[p.status] }}@if (p.deadline) { · due {{ p.deadline | day }} }</p>
        <a class="mt-1 inline-block text-accent" [routerLink]="['/clients', p.clientId]">{{ p.clientName }}</a>
      </div>
      <a class="btn-primary mt-3 w-full" routerLink="/invoices/new" [queryParams]="{ clientId: p.clientId, projectId: p.id }">New invoice</a>

      <h2 class="eyebrow mt-8 mb-2">Milestones</h2>
      @if (p.milestones.length) {
        <div class="list">
          @for (m of p.milestones; track m.id) {
            <div class="row">
              <button type="button" class="min-w-0 flex-1 cursor-pointer text-left" (click)="edit(m)">
                <b class="block truncate">{{ m.name }}</b>
                <span class="text-sm text-muted">{{ m.amount | inr }}@if (m.dueDate) { · due {{ m.dueDate | day }} }</span>
              </button>
              <a class="btn-quiet" routerLink="/invoices/new" [queryParams]="{ clientId: p.clientId, projectId: p.id, milestoneId: m.id }">Invoice</a>
            </div>
          }
        </div>
      }

      @if (editing() !== undefined) {
        <form [formGroup]="form" (ngSubmit)="saveMilestone()" class="card mt-3 flex flex-col gap-3">
          <label class="field">Milestone <input class="input" formControlName="name" /></label>
          <div class="grid grid-cols-2 gap-3">
            <label class="field">Amount (₹) <input class="input" type="number" inputmode="decimal" min="0.01" step="0.01" formControlName="amount" /></label>
            <label class="field">Due date <input class="input" type="date" formControlName="dueDate" /></label>
          </div>
          <div class="flex gap-2">
            <button class="btn-primary flex-1" [disabled]="form.invalid || busy()">Save milestone</button>
            <button type="button" class="btn-quiet" (click)="editing.set(undefined)">Cancel</button>
          </div>
          @if (editing()) { <app-confirm label="Delete milestone" (confirmed)="removeMilestone()" /> }
        </form>
      } @else {
        <button type="button" class="btn-quiet mt-3 w-full" (click)="edit(null)">Add milestone</button>
      }
      @if (invoices.hasValue() && invoices.value().items.length) {
        <h2 class="eyebrow mt-8 mb-2">Invoices</h2>
        <div class="list">
          @for (i of invoices.value().items; track i.id) {
            <a class="row" [routerLink]="['/invoices', i.id]"><span><b class="block">{{ i.number ?? 'Draft' }}</b><span class="text-sm text-muted">{{ i.issueDate | day }}</span></span>
              <span class="text-right"><b class="block">{{ i.total | inr }}</b><app-status [status]="i.status" /></span></a>
          }
        </div>
      }
      <app-error [message]="error()" />
      <app-confirm class="mt-8 block" label="Delete project" (confirmed)="remove()" />
    } @else {
      <app-header heading="Project" back="/projects" />
      @if (project.error()) { <app-error message="This project could not be loaded." /> }
    }`,
})
export class ProjectDetail {
  readonly id = input.required<string>();
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly forms = inject(FormBuilder);

  protected readonly billing = billingTypes;
  protected readonly statuses = projectStatuses;
  protected readonly project = resource({ params: () => this.id(), loader: ({ params }) => this.api.project(params) });
  protected readonly invoices = resource({ params: () => this.id(), loader: ({ params }) => this.api.invoices({ projectId: params, pageSize: 100 }) });
  /** undefined: form closed; null: new milestone; otherwise the one being edited. */
  protected readonly editing = signal<Milestone | null | undefined>(undefined);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly form = this.forms.group({
    name: this.forms.nonNullable.control('', Validators.required),
    amount: this.forms.control<number | null>(null, [Validators.required, Validators.min(0.01)]),
    dueDate: this.forms.nonNullable.control(''),
  });

  protected edit(milestone: Milestone | null) {
    this.form.reset({ name: milestone?.name ?? '', amount: milestone?.amount ?? null, dueDate: milestone?.dueDate ?? '' });
    this.editing.set(milestone);
  }

  protected saveMilestone() {
    const v = this.form.getRawValue();
    return this.change(() => this.api.saveMilestone(this.id(), this.editing()?.id, { name: v.name, amount: v.amount!, dueDate: v.dueDate || null }));
  }

  protected removeMilestone() {
    return this.change(() => this.api.deleteMilestone(this.id(), this.editing()!.id));
  }

  protected async remove() {
    try {
      await this.api.deleteProject(this.id());
      await this.router.navigate(['/projects']);
    } catch (error) {
      this.error.set(describe(error));
    }
  }

  private async change(work: () => Promise<Project>) {
    this.busy.set(true);
    this.error.set('');
    try {
      this.project.set(await work());
      this.editing.set(undefined);
    } catch (error) {
      this.error.set(describe(error));
    } finally {
      this.busy.set(false);
    }
  }
}
