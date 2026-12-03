import { Component, computed, input } from '@angular/core';

const tones = [
  'bg-accent-soft text-accent', 'bg-orange-100 text-orange-800', 'bg-emerald-100 text-emerald-800',
  'bg-sky-100 text-sky-800', 'bg-pink-100 text-pink-800', 'bg-lime-100 text-lime-800',
];

/** Initials on a colour that stays the same for the same name. Decorative: the name is always written beside it. */
@Component({
  selector: 'app-avatar',
  host: { class: 'shrink-0', 'aria-hidden': 'true' },
  template: `<span class="flex size-11 items-center justify-center rounded-2xl font-display text-sm font-bold" [class]="tone()">{{ initials() }}</span>`,
})
export class Avatar {
  readonly name = input.required<string>();

  protected readonly initials = computed(() => {
    const words = this.name().match(/[\p{L}\p{N}]+/gu) ?? [];
    return [words[0], words.length > 1 ? words.at(-1) : undefined].map((w) => w?.[0] ?? '').join('').toUpperCase() || '•';
  });
  protected readonly tone = computed(() => tones[[...this.name()].reduce((sum, c) => sum + c.codePointAt(0)!, 0) % tones.length]);
}
