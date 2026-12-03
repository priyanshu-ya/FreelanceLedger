import { Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Api } from '../../core/api';
import { describe } from '../../core/errors';
import { InrPipe, newId, shrinkPhoto, todayInIndia } from '../../core/format';
import { Client, Payment, PaymentFacts, PaymentMode, PaymentTarget, deletedClient, paymentModes } from '../../core/models';
import { ErrorNote, Header } from '../../shared/ui';

const keyOf = (t: { invoiceId: string | null; milestoneId: string | null }) =>
  t.invoiceId ? 'i:' + t.invoiceId : t.milestoneId ? 'm:' + t.milestoneId : '';

@Component({
  imports: [ReactiveFormsModule, RouterLink, Header, ErrorNote, InrPipe],
  template: `
    <app-header [heading]="id() ? 'Edit payment' : 'Add payment'" [back]="id() ? '/payments/' + id() : '/payments'" />
    @if (ready() && !clients().length) {
      <p class="card mb-4">Add a client first. <a routerLink="/clients/new" class="text-accent">New client</a></p>
    }
    @if (original()?.state === 'confirmed') {
      <p class="mb-4 rounded-xl bg-amber-50 px-4 py-3 text-sm text-amber-900">Your client confirmed this payment. Saving a change removes that badge until they confirm again.</p>
    }
    <form [formGroup]="form" (ngSubmit)="save()">
      <fieldset class="flex min-w-0 flex-col gap-4" [disabled]="!ready()">
        <label class="field">Amount received (₹)
          <input class="input min-h-16 text-3xl font-semibold" type="number" inputmode="decimal" min="0.01" step="0.01" formControlName="amount" />
        </label>
        <label class="field">From
          <select class="input" formControlName="clientId" (change)="clientChanged()">
            <option value="" disabled>Choose a client</option>
            @for (c of clients(); track c.id) { <option [value]="c.id">{{ c.name }}</option> }
          </select>
        </label>
        <div class="field">
          <span id="mode-label">How</span>
          <div class="grid grid-cols-4 gap-2" role="radiogroup" aria-labelledby="mode-label">
            @for (m of modes; track m[0]) {
              <label class="flex min-h-12 cursor-pointer items-center justify-center rounded-xl border bg-white text-base has-checked:border-accent has-checked:bg-accent-soft has-checked:text-accent has-focus-visible:outline-2 border-line">
                <input class="sr-only" type="radio" formControlName="mode" [value]="m[0]" />{{ m[1] }}
              </label>
            }
          </div>
        </div>
        @if (cashWarning()) {
          <p role="alert" class="rounded-xl bg-amber-50 px-4 py-3 text-sm text-amber-900">Receiving ₹2,00,000 or more in cash can attract a penalty equal to the amount (section 269ST). Check with a CA.</p>
        }
        <label class="field">Date <input class="input" type="date" formControlName="paidOn" [max]="today" /></label>
        @if (targets().length) {
          <label class="field">For (optional)
            <select class="input" formControlName="target">
              <option value="">Advance or other</option>
              @for (t of targets(); track key(t)) { <option [value]="key(t)">{{ t.label }} · {{ t.open | inr }} open</option> }
            </select>
          </label>
        }
        <label class="field">Photo proof (optional)
          <input class="input py-2.5 text-sm" type="file" accept="image/*" (change)="pick($event)" />
          @if (original()?.current?.proofFileId && !photo()) { <span class="font-normal text-muted">A photo is already attached. Choosing one replaces it.</span> }
        </label>
        <details class="card">
          <summary class="cursor-pointer text-sm font-medium">Reference, TDS, notes</summary>
          <div class="mt-3 flex flex-col gap-3">
            <label class="field">Reference (UTR, cheque number) <input class="input" formControlName="reference" maxlength="100" /></label>
            <label class="field">TDS deducted by the client (₹) <input class="input" type="number" inputmode="decimal" min="0" step="0.01" formControlName="tdsAmount" /></label>
            <label class="field">Private notes <textarea class="input" rows="2" formControlName="notes"></textarea></label>
          </div>
        </details>
        @if (id()) {
          <label class="field">What changed, and why? <input class="input" formControlName="reason" maxlength="500" /></label>
        }
        <app-error [message]="error()" />
        <button class="btn-primary min-h-14" [disabled]="form.invalid || busy()">{{ busy() ? 'Saving…' : id() ? 'Save new version' : 'Save payment' }}</button>
      </fieldset>
    </form>`,
})
export class PaymentForm implements OnInit {
  readonly id = input<string>();
  readonly clientId = input<string>();
  readonly invoiceId = input<string>();
  readonly milestoneId = input<string>();
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly forms = inject(FormBuilder);

  protected readonly modes = Object.entries(paymentModes);
  protected readonly today = todayInIndia();
  protected readonly key = keyOf;
  protected readonly form = this.forms.group({
    amount: this.forms.control<number | null>(null, [Validators.required, Validators.min(0.01)]),
    clientId: this.forms.nonNullable.control('', Validators.required),
    mode: this.forms.nonNullable.control<PaymentMode>('cash'),
    paidOn: this.forms.nonNullable.control(todayInIndia(), Validators.required),
    target: this.forms.nonNullable.control(''),
    reference: this.forms.nonNullable.control(''),
    tdsAmount: this.forms.control<number | null>(null, Validators.min(0)),
    notes: this.forms.nonNullable.control(''),
    reason: this.forms.nonNullable.control(''),
  });
  private readonly value = toSignal(this.form.valueChanges);
  protected readonly cashWarning = computed(() => {
    this.value();
    const v = this.form.getRawValue();
    return v.mode === 'cash' && (v.amount ?? 0) >= 200_000;
  });

  protected readonly clients = signal<Client[]>([]);
  protected readonly targets = signal<PaymentTarget[]>([]);
  protected readonly original = signal<Payment | null>(null);
  protected readonly photo = signal<File | null>(null);
  protected readonly ready = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  /** Fixed for this form, so tapping save again after a lost reply cannot record the money twice. */
  private readonly requestId = newId();
  private uploaded?: { file: File; id: string };

  async ngOnInit() {
    const id = this.id();
    if (id) this.form.controls.reason.addValidators([Validators.required]);
    try {
      const [options, payment] = await Promise.all([this.api.allClients(), id ? this.api.payment(id) : null]);
      const wanted = payment?.clientId ?? this.clientId();
      if (wanted && !options.some((c) => c.id === wanted)) {
        options.push(payment ? deletedClient(payment) : await this.api.client(wanted));
      }
      this.clients.set(options);
      this.original.set(payment);

      if (payment) {
        const v = payment.current;
        await this.loadTargets(payment.clientId);
        this.form.patchValue({
          amount: v.amount, clientId: payment.clientId, mode: v.mode, paidOn: v.paidOn, target: keyOf(v),
          reference: v.reference ?? '', tdsAmount: v.tdsAmount || null, notes: v.notes ?? '',
        });
        this.form.controls.clientId.disable();
      } else {
        const clientId = wanted ?? (options.length === 1 ? options[0].id : '');
        this.form.patchValue({ clientId });
        if (clientId) await this.loadTargets(clientId);
        const target = keyOf({ invoiceId: this.invoiceId() ?? null, milestoneId: this.milestoneId() ?? null });
        const found = this.targets().find((t) => keyOf(t) === target);
        if (found) this.form.patchValue({ target, amount: found.open });
      }
      this.ready.set(true);
    } catch (error) {
      this.error.set(describe(error));
    }
  }

  protected async clientChanged() {
    this.form.patchValue({ target: '' });
    this.targets.set([]);
    try { await this.loadTargets(this.form.getRawValue().clientId); }
    catch (error) { this.error.set(describe(error)); }
  }

  private async loadTargets(clientId: string) {
    const targets = await this.api.paymentTargets(clientId);
    if (this.form.getRawValue().clientId && this.form.getRawValue().clientId !== clientId) return;
    const current = this.original()?.current;
    if (current && keyOf(current) && !targets.some((t) => keyOf(t) === keyOf(current))) {
      targets.unshift({ invoiceId: current.invoiceId, milestoneId: current.milestoneId, label: current.for ?? 'Current', open: 0 });
    }
    this.targets.set(targets);
  }

  protected pick(event: Event) {
    this.photo.set((event.target as HTMLInputElement).files?.[0] ?? null);
  }

  protected async save() {
    this.busy.set(true);
    this.error.set('');
    const v = this.form.getRawValue();
    try {
      let proofFileId = this.original()?.current.proofFileId ?? null;
      const file = this.photo();
      if (file) {
        if (this.uploaded?.file !== file) {
          const stored = await this.api.uploadPhoto(await shrinkPhoto(file), 'proof.jpg');
          this.uploaded = { file, id: stored.id };
        }
        proofFileId = this.uploaded.id;
      }
      const facts: PaymentFacts = {
        amount: v.amount!, tdsAmount: v.tdsAmount ?? 0, paidOn: v.paidOn, mode: v.mode, reference: v.reference || null,
        invoiceId: v.target.startsWith('i:') ? v.target.slice(2) : null,
        milestoneId: v.target.startsWith('m:') ? v.target.slice(2) : null,
        notes: v.notes || null, proofFileId,
      };
      const id = this.id();
      const saved = id
        ? await this.api.editPayment(id, { ...facts, baseVersion: this.original()!.current.versionNo, reason: v.reason })
        : await this.api.recordPayment({ ...facts, clientId: v.clientId, clientRequestId: this.requestId });
      await this.router.navigate(['/payments', saved.id], { replaceUrl: true });
    } catch (error) {
      this.error.set(describe(error));
    } finally {
      this.busy.set(false);
    }
  }
}
