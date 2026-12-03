import { Routes } from '@angular/router';
import { signedIn } from './core/auth';

export const routes: Routes = [
  { path: 'login', loadComponent: () => import('./features/auth/login').then((m) => m.Login) },
  { path: 'i', loadComponent: () => import('./public/shared-invoice').then((m) => m.SharedInvoicePage) },
  { path: 'c', loadComponent: () => import('./public/confirm-payment').then((m) => m.ConfirmPaymentPage) },
  { path: 'v', loadComponent: () => import('./public/verify-receipt').then((m) => m.VerifyReceiptPage) },
  {
    path: '',
    canActivate: [signedIn],
    loadComponent: () => import('./features/shell/shell').then((m) => m.Shell),
    children: [
      { path: '', loadComponent: () => import('./features/home/home').then((m) => m.Home) },
      { path: 'clients', loadComponent: () => import('./features/clients/client-list').then((m) => m.ClientList) },
      { path: 'clients/new', loadComponent: () => import('./features/clients/client-form').then((m) => m.ClientForm) },
      { path: 'clients/:id', loadComponent: () => import('./features/clients/client-detail').then((m) => m.ClientDetail) },
      { path: 'clients/:id/edit', loadComponent: () => import('./features/clients/client-form').then((m) => m.ClientForm) },
      { path: 'projects', loadComponent: () => import('./features/projects/project-list').then((m) => m.ProjectList) },
      { path: 'projects/new', loadComponent: () => import('./features/projects/project-form').then((m) => m.ProjectForm) },
      { path: 'projects/:id', loadComponent: () => import('./features/projects/project-detail').then((m) => m.ProjectDetail) },
      { path: 'projects/:id/edit', loadComponent: () => import('./features/projects/project-form').then((m) => m.ProjectForm) },
      { path: 'invoices', loadComponent: () => import('./features/invoices/invoice-list').then((m) => m.InvoiceList) },
      { path: 'invoices/new', loadComponent: () => import('./features/invoices/invoice-form').then((m) => m.InvoiceForm) },
      { path: 'invoices/:id', loadComponent: () => import('./features/invoices/invoice-detail').then((m) => m.InvoiceDetail) },
      { path: 'invoices/:id/edit', loadComponent: () => import('./features/invoices/invoice-form').then((m) => m.InvoiceForm) },
      { path: 'payments', loadComponent: () => import('./features/payments/payment-list').then((m) => m.PaymentList) },
      { path: 'payments/new', loadComponent: () => import('./features/payments/payment-form').then((m) => m.PaymentForm) },
      { path: 'payments/:id', loadComponent: () => import('./features/payments/payment-detail').then((m) => m.PaymentDetail) },
      { path: 'payments/:id/edit', loadComponent: () => import('./features/payments/payment-form').then((m) => m.PaymentForm) },
      { path: 'reports', loadComponent: () => import('./features/reports/reports').then((m) => m.Reports) },
      { path: 'activity', loadComponent: () => import('./features/activity/activity').then((m) => m.Activity) },
      { path: 'settings', loadComponent: () => import('./features/settings/settings').then((m) => m.Settings) },
    ],
  },
  { path: '**', redirectTo: '' },
];
