import { Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map } from 'rxjs';
import { Logo } from '../../shared/logo';

const icons = {
  home: 'M3 11.5 12 4l9 7.5M5.5 10v10h13V10',
  clients: 'M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8ZM4.5 20a7.5 7.5 0 0 1 15 0',
  payments: 'M3.5 6.5h17v11h-17zM12 14.5a2.5 2.5 0 1 0 0-5 2.5 2.5 0 0 0 0 5Z',
  invoices: 'M6 3.5h12v17l-3-2-3 2-3-2-3 2zM9 8.5h6M9 12.5h6',
  projects: 'M3.5 7.5h17v12h-17zM9 7.5v-3h6v3',
  reports: 'M5 20V10M12 20V4M19 20v-7',
  activity: 'M3 12h4l3-7 4 14 3-7h4',
  settings: 'M4 7h10M18 7h2M4 17h2M10 17h10M16 9a2 2 0 1 0 0-4 2 2 0 0 0 0 4ZM8 19a2 2 0 1 0 0-4 2 2 0 0 0 0 4Z',
};

@Component({
  imports: [RouterOutlet, RouterLink, RouterLinkActive, Logo],
  styles: `
    .side.is-active { background: rgb(255 255 255 / 0.1); color: white; }
    .tab.is-active { color: var(--color-accent); }
    .tab.is-active .pill { background: var(--color-accent-soft); }
  `,
  template: `
    <aside class="fixed inset-y-0 left-0 z-20 hidden w-64 flex-col gap-6 overflow-y-auto bg-ink p-5 text-white lg:flex">
      <a routerLink="/" class="self-start rounded-2xl"><app-logo /></a>
      @if (!inForm()) {
        <a routerLink="/payments/new" class="btn-pop w-full"><span class="text-xl leading-none" aria-hidden="true">+</span> Add payment</a>
      }
      <nav aria-label="Main">
        <ul class="flex flex-col gap-1">
          @for (item of side; track item.path) {
            <li>
              <a [routerLink]="item.path" routerLinkActive="is-active" [routerLinkActiveOptions]="{ exact: item.path === '/' }" ariaCurrentWhenActive="page"
                 class="side flex min-h-11 items-center gap-3 rounded-2xl px-3.5 text-sm font-medium text-white/65 transition-colors hover:text-white">
                <svg viewBox="0 0 24 24" class="size-5" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path [attr.d]="item.icon" /></svg>
                {{ item.label }}
              </a>
            </li>
          }
        </ul>
      </nav>
      <p class="mt-auto text-xs leading-relaxed text-white/50">Income records for independent designers.</p>
    </aside>

    <div class="lg:pl-64">
      <main class="mx-auto max-w-2xl px-4 pt-6 pb-48 lg:px-10 lg:pt-10 lg:pb-16" [class]="wide() ? 'lg:max-w-6xl' : 'lg:max-w-3xl'">
        <router-outlet />
      </main>
    </div>

    @if (!inForm()) {
      <div class="pointer-events-none fixed inset-x-0 bottom-24 z-10 mx-auto flex max-w-2xl justify-end px-4 pb-[env(safe-area-inset-bottom)] lg:hidden">
        <a routerLink="/payments/new" class="btn-primary pointer-events-auto min-h-14">
          <span class="text-2xl leading-none" aria-hidden="true">+</span> Add payment
        </a>
      </div>
    }
    <nav aria-label="Main" class="fixed inset-x-0 bottom-0 z-10 px-3 pb-[max(0.75rem,env(safe-area-inset-bottom))] lg:hidden">
      <ul class="mx-auto flex max-w-xl rounded-[1.75rem] border border-line bg-white/90 p-1.5 shadow-lift backdrop-blur-md">
        @for (tab of tabs; track tab.path) {
          <li class="flex-1">
            <a [routerLink]="tab.path" routerLinkActive="is-active" [routerLinkActiveOptions]="{ exact: tab.path === '/' }" ariaCurrentWhenActive="page"
               class="tab flex min-h-14 flex-col items-center justify-center gap-0.5 text-[11px] font-semibold text-muted">
              <span class="pill rounded-full px-3.5 py-1 transition-colors">
                <svg viewBox="0 0 24 24" class="size-5.5" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path [attr.d]="tab.icon" /></svg>
              </span>
              {{ tab.label }}
            </a>
          </li>
        }
      </ul>
    </nav>`,
})
export class Shell {
  private readonly router = inject(Router);
  private readonly url = toSignal(
    this.router.events.pipe(filter((e) => e instanceof NavigationEnd), map((e) => e.urlAfterRedirects)),
    { initialValue: this.router.url },
  );
  /** Forms have their own save button where the floating one would sit. */
  protected readonly inForm = computed(() => /\/(new|edit)(\?|$)/.test(this.url()));
  /** The dashboard uses two columns on a large screen; lists and forms stay a readable width. */
  protected readonly wide = computed(() => this.url() === '/');

  protected readonly tabs = [
    { path: '/', label: 'Home', icon: icons.home },
    { path: '/clients', label: 'Clients', icon: icons.clients },
    { path: '/payments', label: 'Payments', icon: icons.payments },
    { path: '/invoices', label: 'Invoices', icon: icons.invoices },
    { path: '/projects', label: 'Projects', icon: icons.projects },
  ];
  protected readonly side = [
    ...this.tabs,
    { path: '/reports', label: 'Reports', icon: icons.reports },
    { path: '/activity', label: 'Activity', icon: icons.activity },
    { path: '/settings', label: 'Settings', icon: icons.settings },
  ];
}
