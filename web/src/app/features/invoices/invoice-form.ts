import { Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Api } from '../../core/api';
import { describe } from '../../core/errors';
import { InrPipe, todayInIndia } from '../../core/format';
import { Client, LineInput, Project } from '../../core/models';
import { ErrorNote, Header } from '../../shared/ui';

const paise = (value: number) => Math.round((value + Number.EPSILON) * 100) / 100;

@Component({
  imports: [ReactiveFormsModule, RouterLink, Header, ErrorNote, InrPipe],
  template: `
    <app-header [heading]="id() ? 'Edit draft' : 'New invoice'" [back]="id() ? '/invoices/' + id() : '/invoices'" />
    @if (ready() && !clients().length) {
      <p class="card mb-4">Add a client first. <a routerLink="/clients/new" class="text-accent">New client</a></p>
    }
    <form [formGroup]="form" (ngSubmit)="save()">
      <fieldset class="flex min-w-0 flex-col gap-4" [disabled]="!ready()">
      <label class="field">Client
        <select class="input" formControlName="clientId" (change)="clientChanged()">
          <option value="" disabled>Choose a client</option>
          @for (c of clients(); track c.id) { <option [value]="c.id">{{ c.name }}</option> }
        </select>
      </label>
      @if (projects().length) {
        <label class="field">Project (optional)
          <select class="input" formControlName="projectId" (change)="form.controls.milestoneId.setValue('')">
            <option value="">None</option>
            @for (p of projects(); track p.id) { <option [value]="p.id">{{ p.title }}</option> }
          </select>
        </label>
      }
      @if (milestones().length) {
        <label class="field">Milestone (optional)
          <select class="input" formControlName="milestoneId" (change)="milestoneChanged()">
            <option value="">None</option>
            @for (m of milestones(); track m.id) { <option [value]="m.id">{{ m.name }}</option> }
          </select>
        </label>
      }
      <div class="grid grid-cols-2 gap-4">
        <label class="field">Issue date <input class="input" type="date" formControlName="issueDate" /></label>
        <label class="field">Due date <input class="input" type="date" formControlName="dueDate" /></label>
      </div>

      <fieldset formArrayName="lines" class="flex flex-col gap-3">
        <legend class="eyebrow mb-2">Items</legend>
        @for (line of lines.controls; track line; let index = $index) {
          <div class="card flex flex-col gap-3" [formGroupName]="index">
            <label class="field">Description <input class="input" formControlName="description" /></label>
            <div class="grid grid-cols-2 gap-3">
              <label class="field">Quantity <input class="input" type="number" inputmode="decimal" min="0.01" step="0.01" formControlName="quantity" /></label>
              <label class="field">Rate (₹) <input class="input" type="number" inputmode="decimal" min="0" step="0.01" formControlName="rate" /></label>
            </div>
            @if (lines.length > 1) { <button type="button" class="min-h-11 cursor-pointer self-end text-sm text-red-700" (click)="lines.removeAt(index)">Remove item</button> }
          </div>
        }
        <button type="button" class="btn-quiet" (click)="addLine()">Add item</button>
      </fieldset>

      <div class="grid grid-cols-2 gap-4">
        <label class="field">Tax name (optional) <input class="input" formControlName="taxLabel" placeholder="GST" /></label>
        <label class="field">Tax % <input class="input" type="number" inputmode="decimal" min="0" max="100" step="0.01" formControlName="taxRate" /></label>
      </div>
      <label class="field">Notes <textarea class="input" rows="2" formControlName="notes"></textarea></label>

      <dl class="card space-y-1">
        <div class="flex justify-between text-muted"><dt>Subtotal</dt><dd>{{ totals().subtotal | inr }}</dd></div>
        @if (totals().tax) { <div class="flex justify-between text-muted"><dt>Tax</dt><dd>{{ totals().tax | inr }}</dd></div> }
        <div class="flex justify-between text-xl font-semibold"><dt>Total</dt><dd>{{ totals().total | inr }}</dd></div>
      </dl>
      <app-error [message]="error()" />
      <button class="btn-primary" [disabled]="form.invalid || busy() || !ready()">Save draft</button>
      </fieldset>
    </form>`,
})
export class InvoiceForm implements OnInit {
  readonly id = input<string>();
  readonly clientId = input<string>();
  readonly projectId = input<string>();
  readonly milestoneId = input<string>();
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly forms = inject(FormBuilder);

  protected readonly form = this.forms.nonNullable.group({
    clientId: ['', Validators.required],
    projectId: '',
    milestoneId: '',
    issueDate: [todayInIndia(), Validators.required],
    dueDate: [todayInIndia(15), Validators.required],
    lines: this.forms.array([this.line()]),
    taxLabel: '',
    taxRate: this.forms.control<number | null>(null, [Validators.min(0), Validators.max(100)]),
    notes: '',
  });
  protected get lines() { return this.form.controls.lines; }

  private readonly value = toSignal(this.form.valueChanges);
  protected readonly clients = signal<Client[]>([]);
  private readonly allProjects = signal<Project[]>([]);
  protected readonly projects = computed(() => {
    this.value();
    return this.allProjects().filter((p) => p.clientId === this.form.controls.clientId.value);
  });
  protected readonly milestones = computed(() => {
    this.value();
    return this.projects().find((p) => p.id === this.form.controls.projectId.value)?.milestones ?? [];
  });
  /** A preview only: the server calculates the amounts that count. */
  protected readonly totals = computed(() => {
    this.value();
    const v = this.form.getRawValue();
    const subtotal = paise(v.lines.reduce((sum, l) => sum + paise((l.quantity || 0) * (l.rate || 0)), 0));
    const tax = paise((subtotal * (v.taxRate || 0)) / 100);
    return { subtotal, tax, total: paise(subtotal + tax) };
  });

  protected readonly ready = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  private line(value?: Partial<LineInput>) {
    return this.forms.nonNullable.group({
      description: [value?.description ?? '', [Validators.required, Validators.maxLength(500)]],
      quantity: [value?.quantity ?? 1, [Validators.required, Validators.min(0.01)]],
      rate: this.forms.control<number | null>(value?.rate ?? null, [Validators.required, Validators.min(0)]),
    });
  }

  protected addLine() {
    this.lines.push(this.line({ rate: this.defaultRate() }));
  }

  private defaultRate() {
    return this.clients().find((c) => c.id === this.form.controls.clientId.value)?.defaultRate ?? undefined;
  }

  protected clientChanged() {
    this.form.patchValue({ projectId: '', milestoneId: '' });
    const first = this.lines.at(0).controls.rate;
    if (first.value === null) first.setValue(this.defaultRate() ?? null);
  }

  /** Choosing a milestone fills an empty first item with it. */
  protected milestoneChanged() {
    const milestone = this.milestones().find((m) => m.id === this.form.controls.milestoneId.value);
    const first = this.lines.at(0);
    if (milestone && !first.controls.description.value) {
      first.patchValue({ description: milestone.name, quantity: 1, rate: milestone.amount });
    }
  }

  async ngOnInit() {
    const id = this.id();
    try {
      const [options, projects, invoice] = await Promise.all([
        this.api.allClients(), this.api.allProjects(), id ? this.api.invoice(id) : null,
      ]);
      const wanted = invoice?.clientId ?? this.clientId();
      if (wanted && !options.some((c) => c.id === wanted)) options.push(await this.api.client(wanted));
      this.clients.set(options);
      this.allProjects.set(projects);

      if (invoice) {
        this.lines.clear();
        for (const line of invoice.lines) this.lines.push(this.line(line));
        this.form.patchValue({
          clientId: invoice.clientId, projectId: invoice.projectId ?? '', milestoneId: invoice.milestoneId ?? '',
          issueDate: invoice.issueDate, dueDate: invoice.dueDate, taxLabel: invoice.taxLabel ?? '',
          taxRate: invoice.taxRate, notes: invoice.notes ?? '',
        });
      } else if (this.clientId()) {
        this.form.patchValue({ clientId: this.clientId() });
        this.clientChanged();
        this.form.patchValue({ projectId: this.projectId() ?? '', milestoneId: this.milestoneId() ?? '' });
        this.milestoneChanged();
      }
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
      const saved = await this.api.saveInvoice(this.id(), {
        clientId: v.clientId, projectId: v.projectId || null, milestoneId: v.milestoneId || null,
        issueDate: v.issueDate, dueDate: v.dueDate, taxLabel: v.taxLabel || null, taxRate: v.taxRate || null,
        notes: v.notes || null,
        lines: v.lines.map((l) => ({ description: l.description, quantity: l.quantity, rate: l.rate! })),
      });
      await this.router.navigate(['/invoices', saved.id], { replaceUrl: true });
    } catch (error) {
      this.error.set(describe(error));
    } finally {
      this.busy.set(false);
    }
  }
}
