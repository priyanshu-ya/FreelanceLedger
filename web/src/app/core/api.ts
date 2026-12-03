import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import * as m from './models';

type Query = Record<string, string | number | null | undefined>;

/** A failed file download carries its problem details inside a Blob; this unpacks them. */
async function readableError(error: unknown) {
  if (!(error instanceof HttpErrorResponse) || !(error.error instanceof Blob)) return error;
  let body: unknown = null;
  try { body = JSON.parse(await error.error.text()); } catch { /* not JSON: a proxy's own error page */ }
  return new HttpErrorResponse({ error: body, status: error.status, statusText: error.statusText, url: error.url ?? undefined });
}

@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1';

  private get<T>(path: string, query: Query = {}) {
    return firstValueFrom(this.http.get<T>(this.base + path, { params: this.params(query) }));
  }
  private params(query: Query) {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(query)) {
      if (value !== null && value !== undefined && value !== '') params = params.set(key, value);
    }
    return params;
  }
  private post<T>(path: string, body: unknown = null) { return firstValueFrom(this.http.post<T>(this.base + path, body)); }
  private put<T>(path: string, body: unknown) { return firstValueFrom(this.http.put<T>(this.base + path, body)); }
  private delete<T>(path: string) { return firstValueFrom(this.http.delete<T>(this.base + path)); }
  private async blob(path: string, query: Query = {}) {
    try {
      return await firstValueFrom(this.http.get(this.base + path, { params: this.params(query), responseType: 'blob' }));
    } catch (error) {
      throw await readableError(error);
    }
  }
  /** Every page of a list, for dropdowns that must offer everything. */
  private async all<T>(path: string) {
    const items: T[] = [];
    for (let page = 1; ; page++) {
      const result = await this.get<m.Page<T>>(path, { page, pageSize: 100 });
      items.push(...result.items);
      if (!result.items.length || items.length >= result.total) return items;
    }
  }

  profile = () => this.get<m.Profile>('/me');
  saveProfile = (body: Partial<m.Profile>) => this.put<m.Profile>('/me', body);

  clients = (query: Query) => this.get<m.Page<m.Client>>('/clients', query);
  allClients = () => this.all<m.Client>('/clients');
  client = (id: string) => this.get<m.Client>(`/clients/${id}`);
  saveClient = (id: string | undefined, body: m.ClientInput) =>
    id ? this.put<m.Client>(`/clients/${id}`, body) : this.post<m.Client>('/clients', body);
  deleteClient = (id: string) => this.delete<void>(`/clients/${id}`);

  projects = (query: Query) => this.get<m.Page<m.Project>>('/projects', query);
  allProjects = () => this.all<m.Project>('/projects');
  project = (id: string) => this.get<m.Project>(`/projects/${id}`);
  saveProject = (id: string | undefined, body: m.ProjectInput) =>
    id ? this.put<m.Project>(`/projects/${id}`, body) : this.post<m.Project>('/projects', body);
  deleteProject = (id: string) => this.delete<void>(`/projects/${id}`);
  saveMilestone = (projectId: string, id: string | undefined, body: m.MilestoneInput) =>
    id ? this.put<m.Project>(`/projects/${projectId}/milestones/${id}`, body)
       : this.post<m.Project>(`/projects/${projectId}/milestones`, body);
  deleteMilestone = (projectId: string, id: string) => this.delete<m.Project>(`/projects/${projectId}/milestones/${id}`);

  invoices = (query: Query) => this.get<m.Page<m.InvoiceSummary>>('/invoices', query);
  invoice = (id: string) => this.get<m.Invoice>(`/invoices/${id}`);
  saveInvoice = (id: string | undefined, body: m.InvoiceDraft) =>
    id ? this.put<m.Invoice>(`/invoices/${id}`, body) : this.post<m.Invoice>('/invoices', body);
  deleteInvoice = (id: string) => this.delete<void>(`/invoices/${id}`);
  finaliseInvoice = (id: string) => this.post<m.Invoice>(`/invoices/${id}/finalise`);
  voidInvoice = (id: string, reason: string) => this.post<m.Invoice>(`/invoices/${id}/void`, { reason });
  duplicateInvoice = (id: string) => this.post<m.Invoice>(`/invoices/${id}/duplicate`);
  invoicePdf = (id: string) => this.blob(`/invoices/${id}/pdf`);
  shareInvoice = (id: string) => this.post<m.ShareLink>(`/invoices/${id}/share-link`);
  unshareInvoice = (id: string) => this.delete<void>(`/invoices/${id}/share-link`);

  payments = (query: Query) => this.get<m.Page<m.PaymentSummary>>('/payments', query);
  payment = (id: string) => this.get<m.Payment>(`/payments/${id}`);
  paymentTargets = (clientId: string) => this.get<m.PaymentTarget[]>('/payments/targets', { clientId });
  recordPayment = (body: m.NewPayment) => this.post<m.Payment>('/payments', body);
  editPayment = (id: string, body: m.PaymentEdit) => this.post<m.Payment>(`/payments/${id}/versions`, body);
  voidPayment = (id: string, reason: string) => this.post<m.Payment>(`/payments/${id}/void`, { reason });
  receiptPdf = (id: string) => this.blob(`/payments/${id}/receipt/pdf`);
  confirmationLink = (id: string) => this.post<m.ShareLink>(`/payments/${id}/confirmation-link`);
  uploadPhoto = (photo: Blob, name: string) => {
    const form = new FormData();
    form.append('file', photo, name);
    return this.post<{ id: string }>('/files', form);
  };
  photo = (id: string) => this.blob(`/files/${id}`);

  dashboard = () => this.get<m.Dashboard>('/dashboard');
  income = (period: Query) => this.get<m.IncomeStatement>('/reports/income', period);
  incomeFile = (period: Query, format: 'pdf' | 'csv') => this.blob('/reports/income', { ...period, format });

  audit = (query: Query) => this.get<m.Page<m.AuditEntry>>('/audit', query);
  auditCheck = () => this.get<m.ChainCheck>('/audit/verify');

  confirmation = (token: string) => this.get<m.ConfirmationView>(`/public/confirmations/${encodeURIComponent(token)}`);
  confirmPayment = (token: string) => this.post<m.ConfirmationView>(`/public/confirmations/${encodeURIComponent(token)}/confirm`);
  verifyReceipt = (code: string) => this.get<m.VerificationView>(`/public/verify/${encodeURIComponent(code)}`);

  sharedInvoice = (token: string) => this.get<m.SharedInvoice>(`/public/invoices/${encodeURIComponent(token)}`);
}
