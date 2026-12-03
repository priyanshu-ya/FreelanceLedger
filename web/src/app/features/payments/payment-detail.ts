import { Component, DestroyRef, effect, inject, input, resource, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../../core/api';
import { describe } from '../../core/errors';
import { DayPipe, InrPipe, IstPipe, formatRupees, linksStayOnThisComputer, saveFile, whatsAppLink } from '../../core/format';
import { Payment, paymentModes } from '../../core/models';
import { ErrorNote, Header } from '../../shared/ui';
import { PaymentBadge } from './payment-badge';

@Component({
  imports: [RouterLink, Header, ErrorNote, PaymentBadge, InrPipe, DayPipe, IstPipe],
  template: `
    @if (payment.hasValue()) {
      @let p = payment.value();
      @let v = p.current;
      <app-header [heading]="p.receiptNumber" back="/payments">
        @if (p.state !== 'void') { <a routerLink="edit" class="btn-quiet">Edit</a> }
      </app-header>

      <div class="card">
        <p class="figure-xl mb-2" [class.line-through]="p.state === 'void'">{{ v.amount | inr }}</p>
        <app-payment-badge [state]="p.state" />
        <p class="mt-2">from <a class="text-accent" [routerLink]="['/clients', p.clientId]">{{ p.clientName }}</a></p>
        <p class="text-sm text-muted">{{ v.paidOn | day }} · {{ modes[v.mode] }}@if (v.reference) { · {{ v.reference }} }</p>
        @if (v.for) { <p class="text-sm text-muted">{{ v.for }}</p> }
        @if (v.tdsAmount) { <p class="text-sm text-muted">TDS deducted {{ v.tdsAmount | inr }}</p> }
        @if (v.notes) { <p class="mt-1 text-sm whitespace-pre-line">{{ v.notes }}</p> }
        @if (p.voidedAt) { <p class="mt-2 text-sm text-red-700">Voided {{ p.voidedAt | ist }}: {{ p.voidReason }}</p> }
        @if (p.confirmation) {
          <p class="mt-2 text-sm text-emerald-800">Confirmed {{ p.confirmation.confirmedAt | ist }} from {{ p.confirmation.ip ?? 'an unknown address' }}</p>
        }
      </div>

      @if (p.warnings.length) {
        <div role="alert" class="mt-3 rounded-xl bg-amber-50 px-4 py-3 text-sm text-amber-900">
          @for (w of p.warnings; track w) { <p>{{ w }}</p> }
        </div>
      }
      <app-error [message]="error()" />

      <div class="mt-4 flex flex-col gap-3">
        @if (p.state === 'unconfirmed') {
          @if (link()) {
            <div class="card flex flex-col gap-2">
              <label class="field">Confirmation link (works once, until {{ expires() | ist }})
                <input class="input" readonly [value]="link()" (focus)="$any($event.target).select()" />
              </label>
              @if (localOnly) {
                <p role="note" class="rounded-2xl bg-amber-50 px-4 py-3 text-sm text-amber-900">This link opens only on this computer, so your client cannot use it yet. FreelanceLedger needs to be online first.</p>
              }
              <div class="grid grid-cols-3 gap-2">
                <a class="btn-primary px-2" [href]="whatsApp(p)" target="_blank" rel="noopener">WhatsApp</a>
                <a class="btn-quiet px-2" [href]="sms(p)">SMS</a>
                <button class="btn-quiet px-2" (click)="copy()">{{ copied() ? 'Copied' : 'Copy' }}</button>
              </div>
              <button class="btn-quiet" (click)="refresh()">Check if confirmed</button>
            </div>
          } @else {
            <button class="btn-primary" (click)="ask()" [disabled]="busy()">Ask client to confirm</button>
            @if (p.linkExpiresAt) { <p class="text-center text-sm text-muted">A link is waiting until {{ p.linkExpiresAt | ist }}. A new one replaces it.</p> }
          }
        }
        <button class="btn-quiet" (click)="receipt(p)" [disabled]="busy()">Download receipt</button>
        @if (v.proofFileId) {
          @if (photoUrl()) { <img class="w-full rounded-2xl border border-line" [src]="photoUrl()" alt="Photo proof of this payment" /> }
          @else { <button class="btn-quiet" (click)="showPhoto(v.proofFileId)" [disabled]="busy()">View photo proof</button> }
        }
        @if (p.state !== 'void') {
          @if (voiding()) {
            <div class="card flex flex-col gap-2">
              <label class="field">Why is it being voided? <input class="input" #reason maxlength="500" /></label>
              <p class="text-sm text-muted">The record stays, marked void. This cannot be undone.</p>
              <div class="flex gap-2">
                <button class="btn-danger flex-1" (click)="voidIt(reason.value)" [disabled]="busy()">Void payment</button>
                <button class="btn-quiet" (click)="voiding.set(false)">Keep</button>
              </div>
            </div>
          } @else {
            <button class="btn-danger" (click)="voiding.set(true)">Void</button>
          }
        }
      </div>

      @if (p.history.length > 1) {
        <h2 class="eyebrow mt-8 mb-2">History</h2>
        <ul class="list">
          @for (h of p.history; track h.versionNo) {
            <li class="border-b border-line px-4 py-3 last:border-b-0">
              <div class="flex justify-between"><b>Version {{ h.versionNo }}</b><b>{{ h.amount | inr }}</b></div>
              <p class="text-sm text-muted">{{ h.createdAt | ist }} · {{ modes[h.mode] }} on {{ h.paidOn | day }}</p>
              @if (h.editReason) { <p class="text-sm">{{ h.editReason }}</p> }
              @if (h.confirmedAt) { <p class="text-sm text-emerald-800">Client confirmed this version</p> }
            </li>
          }
        </ul>
      }
    } @else {
      <app-header heading="Payment" back="/payments" />
      @if (payment.error()) { <app-error message="This payment could not be loaded." /> }
    }`,
})
export class PaymentDetail {
  readonly id = input.required<string>();
  private readonly api = inject(Api);

  protected readonly modes = paymentModes;
  protected readonly payment = resource({ params: () => this.id(), loader: ({ params }) => this.api.payment(params) });
  protected readonly link = signal('');
  protected readonly expires = signal('');
  protected readonly copied = signal(false);
  protected readonly voiding = signal(false);
  protected readonly photoUrl = signal('');
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  constructor() {
    effect(() => {
      this.id();
      this.link.set('');
      this.voiding.set(false);
      this.error.set('');
      // Only a change of payment should drop the photo, not the photo being set.
      untracked(() => this.releasePhoto());
    });
    inject(DestroyRef).onDestroy(() => this.releasePhoto());
  }

  protected ask() {
    return this.run(async () => {
      const link = await this.api.confirmationLink(this.id());
      this.expires.set(link.expiresAt);
      this.link.set(`${location.origin}/c#${link.token}`);
      this.copied.set(false);
    });
  }

  protected refresh() { return this.run(async () => this.payment.set(await this.api.payment(this.id()))); }

  private message(p: Payment) {
    return `Hi ${p.clientName}, please confirm the payment of ${formatRupees(p.current.amount)} (${p.receiptNumber}): ${this.link()}`;
  }

  protected readonly localOnly = linksStayOnThisComputer();

  protected whatsApp(p: Payment) { return whatsAppLink(p.clientPhone, this.message(p)); }
  protected sms(p: Payment) { return `sms:${(p.clientPhone ?? '').replace(/[^\d+]/g, '')}?body=${encodeURIComponent(this.message(p))}`; }

  protected copy() {
    return this.run(async () => {
      await navigator.clipboard.writeText(this.link());
      this.copied.set(true);
    });
  }

  protected receipt(p: Payment) {
    return this.run(async () => saveFile(await this.api.receiptPdf(p.id), `receipt-${p.receiptNumber.replaceAll('/', '-')}.pdf`));
  }

  protected showPhoto(fileId: string) {
    return this.run(async () => this.photoUrl.set(URL.createObjectURL(await this.api.photo(fileId))));
  }

  protected voidIt(reason: string) {
    return this.run(async () => {
      this.payment.set(await this.api.voidPayment(this.id(), reason));
      this.voiding.set(false);
      this.link.set('');
    });
  }

  private releasePhoto() {
    const url = this.photoUrl();
    if (url) URL.revokeObjectURL(url);
    this.photoUrl.set('');
  }

  private async run(work: () => Promise<void>) {
    this.busy.set(true);
    this.error.set('');
    try { await work(); }
    catch (error) { this.error.set(describe(error)); }
    finally { this.busy.set(false); }
  }
}
