import { Component, effect, inject, input, resource, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { Api } from '../../core/api';
import { describe } from '../../core/errors';
import { DayPipe, InrPipe, IstPipe, formatRupees, linksStayOnThisComputer, saveFile, whatsAppLink } from '../../core/format';
import { Invoice } from '../../core/models';
import { ConfirmButton, ErrorNote, Header, StatusChip } from '../../shared/ui';
import { PaymentRows } from '../payments/payment-rows';
import { InvoiceLines } from './invoice-lines';

@Component({
  imports: [RouterLink, Header, ErrorNote, ConfirmButton, StatusChip, InvoiceLines, PaymentRows, InrPipe, DayPipe, IstPipe],
  template: `
    @if (invoice.hasValue()) {
      @let i = invoice.value();
      <app-header [heading]="i.number ?? 'Draft invoice'" back="/invoices">
        @if (i.status === 'draft') { <a routerLink="edit" class="btn-quiet">Edit</a> }
      </app-header>

      <div class="card">
        <div class="flex items-start justify-between gap-3">
          <p class="text-3xl font-semibold">{{ i.total | inr }}</p>
          <app-status [status]="i.status" />
        </div>
        <a class="text-accent" [routerLink]="['/clients', i.clientId]">{{ i.clientName }}</a>
        <p class="text-sm text-muted">Issued {{ i.issueDate | day }} · due {{ i.dueDate | day }}</p>
        @if (i.paid > 0) { <p class="text-sm text-muted">Received {{ i.paid | inr }} · balance {{ i.balance | inr }}</p> }
        @if (i.finalisedAt) { <p class="text-xs text-muted">Finalised {{ i.finalisedAt | ist }}</p> }
        @if (i.voidReason) { <p class="mt-2 text-sm text-red-700">Voided: {{ i.voidReason }}</p> }
      </div>

      <app-invoice-lines class="mt-3 block" [invoice]="i" />
      @if (payments.hasValue() && payments.value().items.length) {
        <h2 class="eyebrow mt-6 mb-2">Payments</h2>
        <app-payment-rows [payments]="payments.value().items" />
      }
      @if (i.status !== 'draft' && i.status !== 'void' && i.balance > 0) {
        <a class="btn-primary mt-4 w-full" routerLink="/payments/new" [queryParams]="{ clientId: i.clientId, invoiceId: i.id }">Record payment</a>
      }
      <app-error [message]="error()" />

      <div class="mt-4 flex flex-col gap-3">
        @if (i.status === 'draft') {
          <button class="btn-primary" (click)="finalise()" [disabled]="busy()">Finalise and number</button>
          <p class="text-center text-sm text-muted">Finalising gives it a number. After that it cannot be edited.</p>
          <button class="btn-quiet" (click)="pdf(i)" [disabled]="busy()">Preview PDF</button>
          <app-confirm label="Delete draft" (confirmed)="remove()" />
        } @else {
          @if (i.status !== 'void') {
            @if (link()) {
              <div class="card flex flex-col gap-2">
                <label class="field">Link for your client (valid 90 days)
                  <input class="input" readonly [value]="link()" (focus)="$any($event.target).select()" />
                </label>
                @if (localOnly) {
                  <p role="note" class="rounded-2xl bg-amber-50 px-4 py-3 text-sm text-amber-900">This link opens only on this computer, so your client cannot use it yet. FreelanceLedger needs to be online first.</p>
                }
                <div class="grid grid-cols-2 gap-2">
                  <a class="btn-primary" [href]="whatsApp(i)" target="_blank" rel="noopener">WhatsApp</a>
                  <button class="btn-quiet" (click)="copy()">{{ copied() ? 'Copied' : 'Copy link' }}</button>
                </div>
              </div>
            } @else {
              <button class="btn-primary" (click)="share()" [disabled]="busy()">{{ i.hasShareLink ? 'New share link' : 'Share link' }}</button>
              @if (i.hasShareLink) { <p class="text-center text-sm text-muted">A new link switches off the one you sent earlier.</p> }
            }
            @if (i.hasShareLink) { <button class="btn-quiet" (click)="unshare()" [disabled]="busy()">Switch off share link</button> }
          }
          <button class="btn-quiet" (click)="pdf(i)" [disabled]="busy()">Download PDF</button>
          <button class="btn-quiet" (click)="duplicate()" [disabled]="busy()">Duplicate</button>
          @if (i.status !== 'void' && i.paid === 0) {
            @if (voiding()) {
              <div class="card flex flex-col gap-2">
                <label class="field">Why is it being voided? <input class="input" #reason maxlength="500" /></label>
                <div class="flex gap-2">
                  <button class="btn-danger flex-1" (click)="voidIt(reason.value)" [disabled]="busy()">Void invoice</button>
                  <button class="btn-quiet" (click)="voiding.set(false)">Keep</button>
                </div>
              </div>
            } @else {
              <button class="btn-danger" (click)="voiding.set(true)">Void</button>
            }
          }
        }
      </div>
    } @else {
      <app-header heading="Invoice" back="/invoices" />
      @if (invoice.error()) { <app-error message="This invoice could not be loaded." /> }
    }`,
})
export class InvoiceDetail {
  readonly id = input.required<string>();
  private readonly api = inject(Api);
  private readonly router = inject(Router);

  protected readonly invoice = resource({ params: () => this.id(), loader: ({ params }) => this.api.invoice(params) });
  protected readonly payments = resource({ params: () => this.id(), loader: ({ params }) => this.api.payments({ invoiceId: params, pageSize: 50 }) });
  protected readonly link = signal('');
  protected readonly copied = signal(false);
  protected readonly voiding = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  private clientPhone: string | null = null;

  constructor() {
    // The component is reused when moving to a duplicate, so per-invoice state starts again.
    effect(() => {
      this.id();
      this.link.set('');
      this.voiding.set(false);
      this.error.set('');
    });
  }

  protected finalise() { return this.change(() => this.api.finaliseInvoice(this.id())); }

  protected voidIt(reason: string) {
    return this.change(() => this.api.voidInvoice(this.id(), reason));
  }

  protected duplicate() {
    return this.run(async () => {
      const copy = await this.api.duplicateInvoice(this.id());
      await this.router.navigate(['/invoices', copy.id]);
    });
  }

  protected remove() {
    return this.run(async () => {
      await this.api.deleteInvoice(this.id());
      await this.router.navigate(['/invoices']);
    });
  }

  protected pdf(invoice: Invoice) {
    return this.run(async () => saveFile(await this.api.invoicePdf(invoice.id), `invoice-${invoice.number?.replace('/', '-') ?? 'draft'}.pdf`));
  }

  protected share() {
    return this.run(async () => {
      const [share, client] = await Promise.all([
        this.api.shareInvoice(this.id()),
        this.api.client(this.invoice.value()!.clientId).catch(() => null),
      ]);
      this.clientPhone = client?.phone ?? null;
      // The token sits after '#', which browsers never send to the web server or its logs.
      this.link.set(`${location.origin}/i#${share.token}`);
      this.copied.set(false);
      this.invoice.update((i) => i && { ...i, hasShareLink: true });
    });
  }

  protected unshare() {
    return this.run(async () => {
      await this.api.unshareInvoice(this.id());
      this.link.set('');
      this.invoice.update((i) => i && { ...i, hasShareLink: false });
    });
  }

  protected readonly localOnly = linksStayOnThisComputer();

  protected whatsApp(i: Invoice) {
    return whatsAppLink(this.clientPhone, `Hi ${i.clientName}, here is invoice ${i.number} for ${formatRupees(i.total)}: ${this.link()}`);
  }

  protected copy() {
    return this.run(async () => {
      await navigator.clipboard.writeText(this.link());
      this.copied.set(true);
    });
  }

  private change(work: () => Promise<Invoice>) {
    return this.run(async () => {
      this.invoice.set(await work());
      this.voiding.set(false);
    });
  }

  private async run(work: () => Promise<void>) {
    this.busy.set(true);
    this.error.set('');
    try { await work(); }
    catch (error) { this.error.set(describe(error)); }
    finally { this.busy.set(false); }
  }
}
