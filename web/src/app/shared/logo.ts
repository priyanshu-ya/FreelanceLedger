import { Component } from '@angular/core';

@Component({
  selector: 'app-logo',
  host: { class: 'inline-flex items-center gap-2.5' },
  template: `
    <span class="flex size-10 items-center justify-center rounded-2xl bg-pop text-ink" aria-hidden="true">
      <svg viewBox="0 0 24 24" class="size-6" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"><path d="M8 20V4h10M8 12h8" /></svg>
    </span>
    <span class="font-display text-lg font-bold tracking-tight">FreelanceLedger</span>`,
})
export class Logo {}
