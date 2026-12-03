import { signal } from '@angular/core';
import { describe } from './errors';
import { Page } from './models';

/** A list that grows with "load more" and starts again when its filters change. */
export class PagedList<T> {
  readonly items = signal<T[]>([]);
  readonly total = signal(0);
  readonly loading = signal(false);
  readonly error = signal('');
  private page = 0;
  private run = 0;

  constructor(private readonly fetch: (page: number) => Promise<Page<T>>) {}

  reload() {
    this.page = 0;
    return this.load(true);
  }

  more() { return this.load(false); }

  private async load(replace: boolean) {
    const run = ++this.run;
    this.loading.set(true);
    this.error.set('');
    try {
      const result = await this.fetch(this.page + 1);
      if (run !== this.run) return; // a newer search replaced this one
      this.page++;
      this.items.update((current) => (replace ? result.items : [...current, ...result.items]));
      this.total.set(result.total);
    } catch (error) {
      if (run === this.run) this.error.set(describe(error));
    } finally {
      if (run === this.run) this.loading.set(false);
    }
  }
}
