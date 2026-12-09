// Hand-written mirror of the API contract. Regenerate with `npm run types` once docs/openapi.yaml is exported from Swagger.
export interface PageMeta { page: number; size: number; totalElements: number; totalPages: number }
export interface Page<T> { items: T[]; meta: PageMeta }
export interface Address { line1: string; line2?: string | null; city: string; country: string }
export interface Customer { id: string; name: string; taxId: string; email?: string | null; phone?: string | null; address: Address; version: number }
export interface CreateCustomer { name: string; taxId: string; email?: string; phone?: string; address: Address }
export interface InvoiceLine { id: string; description: string; quantity: number; unitPrice: number; discountPercent: number; taxPercent: number; net: number; tax: number }
export interface Invoice {
  id: string; customerId: string; series: string; number?: string | null; status: string; currency: string
  issueDate?: string | null; dueDate: string; net: number; tax: number; total: number; paid: number; outstanding: number
  cancelReason?: string | null; lines: InvoiceLine[]
}
export interface AuthTokens { accessToken: string; refreshToken: string; expiresIn: number; tokenType: string; role: Role }
export type Role = 'Owner' | 'Admin' | 'Accountant' | 'Viewer'
export interface Problem { type: string; title: string; status: number; detail: string; code?: string; traceId?: string }
