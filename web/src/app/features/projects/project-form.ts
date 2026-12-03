import { Component, OnInit, inject, input, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Api } from '../../core/api';
import { describe } from '../../core/errors';
import { BillingType, Client, ProjectStatus, billingTypes, deletedClient, projectStatuses } from '../../core/models';
import { ErrorNote, Header } from '../../shared/ui';

@Component({
  imports: [ReactiveFormsModule, RouterLink, Header, ErrorNote],
  template: `
    <app-header [heading]="id() ? 'Edit project' : 'New project'" [back]="id() ? '/projects/' + id() : '/projects'" />
    @if (ready() && !clients().length) {
      <p class="card">Add a client first. <a routerLink="/clients/new" class="text-accent">New client</a></p>
    }
    <form [formGroup]="form" (ngSubmit)="save()">
      <fieldset class="flex min-w-0 flex-col gap-4" [disabled]="!ready()">
      <label class="field">Client
        <select class="input" formControlName="clientId">
          <option value="" disabled>Choose a client</option>
          @for (c of clients(); track c.id) { <option [value]="c.id">{{ c.name }}</option> }
        </select>
      </label>
      <label class="field">Title <input class="input" formControlName="title" /></label>
      <div class="grid grid-cols-2 gap-4">
        <label class="field">Billing
          <select class="input" formControlName="billingType">
            @for (o of billingOptions; track o[0]) { <option [value]="o[0]">{{ o[1] }}</option> }
          </select>
        </label>
        <label class="field">Status
          <select class="input" formControlName="status">
            @for (o of statusOptions; track o[0]) { <option [value]="o[0]">{{ o[1] }}</option> }
          </select>
        </label>
      </div>
      <label class="field">{{ amountLabel() }} <input class="input" type="number" inputmode="decimal" min="0" step="0.01" formControlName="totalAmount" /></label>
      <label class="field">Deadline <input class="input" type="date" formControlName="deadline" /></label>
      <app-error [message]="error()" />
      <button class="btn-primary" [disabled]="form.invalid || busy() || !ready()">Save project</button>
      </fieldset>
    </form>`,
})
export class ProjectForm implements OnInit {
  readonly id = input<string>();
  readonly clientId = input<string>();
  private readonly api = inject(Api);
  private readonly router = inject(Router);

  protected readonly billingOptions = Object.entries(billingTypes);
  protected readonly statusOptions = Object.entries(projectStatuses);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    clientId: ['', Validators.required],
    title: ['', [Validators.required, Validators.maxLength(200)]],
    billingType: 'fixed' as BillingType,
    status: 'active' as ProjectStatus,
    totalAmount: [0, [Validators.required, Validators.min(0)]],
    deadline: '',
  });
  protected readonly clients = signal<Client[]>([]);
  protected readonly ready = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected amountLabel() {
    return { fixed: 'Total amount (₹)', hourly: 'Estimated total (₹)', retainer: 'Amount per period (₹)' }[this.form.controls.billingType.value];
  }

  async ngOnInit() {
    const id = this.id();
    try {
      const [options, project] = await Promise.all([this.api.allClients(), id ? this.api.project(id) : null]);
      if (project && !options.some((c) => c.id === project.clientId)) options.push(deletedClient(project));
      this.clients.set(options);
      if (project) this.form.patchValue({ ...project, deadline: project.deadline ?? '' });
      else this.form.patchValue({ clientId: this.clientId() ?? '' });
      this.ready.set(true);
    } catch (error) {
      this.error.set(describe(error));
    }
  }

  protected async save() {
    this.busy.set(true);
    this.error.set('');
    const v = this.form.getRawValue();
    try {
      const saved = await this.api.saveProject(this.id(), { ...v, deadline: v.deadline || null });
      await this.router.navigate(['/projects', saved.id], { replaceUrl: true });
    } catch (error) {
      this.error.set(describe(error));
    } finally {
      this.busy.set(false);
    }
  }
}
