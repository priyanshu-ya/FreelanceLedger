export interface Page<T> { items: T[]; total: number; pageNumber: number; pageSize: number; }

export interface Profile {
  displayName: string | null; email: string | null; phone: string | null; businessName: string | null;
  address: string | null; pan: string | null; gstin: string | null; upiId: string | null; bankDetails: string | null;
}

export interface ClientInput { name: string; phone: string | null; email: string | null; notes: string | null; defaultRate: number | null; }
export interface Client extends ClientInput { id: string; }

/** Stands in for a deleted client in a dropdown, using the name kept on an older record. */
export const deletedClient = (record: { clientId: string; clientName: string }): Client =>
  ({ id: record.clientId, name: record.clientName + ' (deleted)', phone: null, email: null, notes: null, defaultRate: null });

export const billingTypes = { fixed: 'Fixed price', hourly: 'Hourly', retainer: 'Retainer' } as const;
export const projectStatuses = { planned: 'Planned', active: 'Active', onHold: 'On hold', completed: 'Completed', cancelled: 'Cancelled' } as const;
export type BillingType = keyof typeof billingTypes;
export type ProjectStatus = keyof typeof projectStatuses;

export interface ProjectInput {
  clientId: string; title: string; billingType: BillingType; totalAmount: number; status: ProjectStatus; deadline: string | null;
}
export interface MilestoneInput { name: string; amount: number; dueDate: string | null; }
export interface Milestone extends MilestoneInput { id: string; }
export interface Project extends ProjectInput { id: string; clientName: string; milestones: Milestone[]; }

export const invoiceStatuses = { draft: 'Draft', sent: 'Sent', partial: 'Partly paid', paid: 'Paid', overdue: 'Overdue', void: 'Void' } as const;
export type InvoiceStatus = keyof typeof invoiceStatuses;

export interface LineInput { description: string; quantity: number; rate: number; }
export interface Line extends LineInput { amount: number; }
export interface InvoiceDraft {
  clientId: string; projectId: string | null; milestoneId: string | null; issueDate: string; dueDate: string;
  taxLabel: string | null; taxRate: number | null; notes: string | null; lines: LineInput[];
}
export interface InvoiceSummary {
  id: string; number: string | null; clientId: string; clientName: string; issueDate: string; dueDate: string;
  total: number; paid: number; balance: number; status: InvoiceStatus;
}
export interface Invoice extends InvoiceSummary {
  projectId: string | null; milestoneId: string | null; subtotal: number; taxLabel: string | null; taxRate: number | null;
  taxAmount: number; notes: string | null; voidReason: string | null; finalisedAt: string | null; hasShareLink: boolean; lines: Line[];
}
export interface ShareLink { token: string; expiresAt: string; }
export interface SharedInvoice {
  number: string; clientName: string; issueDate: string; dueDate: string; status: InvoiceStatus; subtotal: number;
  taxLabel: string | null; taxRate: number | null; taxAmount: number; total: number; paid: number; balance: number;
  notes: string | null; lines: Line[]; seller: Seller;
}
export interface Seller {
  name: string; address: string | null; pan: string | null; gstin: string | null; upiId: string | null;
  bankDetails: string | null; email: string | null; phone: string | null;
}

export const paymentModes = { cash: 'Cash', upi: 'UPI', bank: 'Bank', cheque: 'Cheque' } as const;
export type PaymentMode = keyof typeof paymentModes;
export type PaymentState = 'unconfirmed' | 'confirmed' | 'void';

export interface PaymentFacts {
  amount: number; tdsAmount: number; paidOn: string; mode: PaymentMode; reference: string | null;
  invoiceId: string | null; milestoneId: string | null; notes: string | null; proofFileId: string | null;
}
export interface NewPayment extends PaymentFacts { clientId: string; clientRequestId: string; }
export interface PaymentEdit extends PaymentFacts { baseVersion: number; reason: string; }
export interface PaymentSummary {
  id: string; receiptNumber: string; clientId: string; clientName: string; amount: number; tdsAmount: number;
  paidOn: string; mode: PaymentMode; invoiceNumber: string | null; state: PaymentState;
}
export interface PaymentVersion extends PaymentFacts {
  versionNo: number; for: string | null; editReason: string | null; createdAt: string; confirmedAt: string | null;
}
export interface Payment {
  id: string; receiptNumber: string; clientId: string; clientName: string; clientPhone: string | null; state: PaymentState;
  voidedAt: string | null; voidReason: string | null; current: PaymentVersion;
  confirmation: Confirmation | null;
  linkExpiresAt: string | null; warnings: string[]; history: PaymentVersion[];
}
export interface Confirmation { confirmedAt: string; ip: string | null; userAgent: string | null; }
export interface PaymentTarget { invoiceId: string | null; milestoneId: string | null; label: string; open: number; }
export interface ConfirmationView {
  receiptNumber: string; sellerName: string; clientName: string; amount: number; tdsAmount: number; paidOn: string;
  mode: PaymentMode; for: string | null; confirmedAt: string | null;
}
export interface VerificationView {
  receiptNumber: string; revision: number; sellerName: string; clientName: string; amount: number; tdsAmount: number;
  paidOn: string; mode: PaymentMode; isVoid: boolean; voidedAt: string | null; confirmedAt: string | null;
}
export interface AuditEntry {
  sequence: number; occurredAt: string; actorType: 'user' | 'client' | 'system'; action: string; entityType: string;
  entityId: string; before: string | null; after: string | null; ip: string | null; hash: string;
}
export interface MonthReceived { month: string; received: number; confirmed: number; }
export interface Owed { count: number; amount: number; }
export interface Dashboard { thisMonth: MonthReceived; pending: Owed; overdue: Owed; months: MonthReceived[]; }
export interface Totals { count: number; amount: number; tds: number; gross: number; confirmedCount: number; confirmedAmount: number; }
export interface Period { key: string; title: string; from: string; to: string; }
export interface ModeTotals { mode: PaymentMode; totals: Totals; }
export interface MonthTotals { month: string; title: string; totals: Totals; }
export interface IncomeRow {
  paidOn: string; receiptNumber: string; revision: number; clientName: string; mode: PaymentMode; reference: string | null;
  for: string | null; amount: number; tdsAmount: number; confirmedAt: string | null;
}
export interface IncomeStatement {
  period: Period; totals: Totals; byMode: ModeTotals[]; byMonth: MonthTotals[]; rows: IncomeRow[]; voidedReceipts: string[];
}
export interface ChainCheck { intact: boolean; entries: number; brokenAt: number | null; }
