using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Billing.Infrastructure.Database;

[DbContext(typeof(AppDbContext))]
[Migration("20261208000000_Initial")]
public sealed class InitialMigration : Migration
{
    protected override void Up(MigrationBuilder m) => m.Sql("""
        CREATE TABLE tenants (id uuid PRIMARY KEY, name text NOT NULL, slug text NOT NULL UNIQUE, currency char(3) NOT NULL DEFAULT 'AOA');
        CREATE TABLE users (id uuid PRIMARY KEY, tenant_id uuid NOT NULL REFERENCES tenants(id), email text NOT NULL, name text NOT NULL,
          password_hash text NOT NULL, role text NOT NULL CHECK (role IN ('Owner','Admin','Accountant','Viewer')),
          failed_attempts int NOT NULL DEFAULT 0, locked_until timestamptz, UNIQUE (tenant_id, email));
        CREATE TABLE refresh_tokens (id uuid PRIMARY KEY, user_id uuid NOT NULL REFERENCES users(id) ON DELETE CASCADE, family_id uuid NOT NULL,
          token_hash text NOT NULL UNIQUE, expires_at timestamptz NOT NULL, revoked_at timestamptz);
        CREATE TABLE customers (id uuid PRIMARY KEY, tenant_id uuid NOT NULL REFERENCES tenants(id), name text NOT NULL, tax_id text NOT NULL,
          email text, phone text, address_line1 text NOT NULL, address_line2 text, address_city text NOT NULL, address_country text NOT NULL,
          deleted_at timestamptz);
        CREATE UNIQUE INDEX uq_customers_tenant_tax ON customers(tenant_id, tax_id) WHERE deleted_at IS NULL;
        CREATE TABLE invoices (id uuid PRIMARY KEY, tenant_id uuid NOT NULL REFERENCES tenants(id), customer_id uuid NOT NULL REFERENCES customers(id),
          series text NOT NULL, number text, currency char(3) NOT NULL, status text NOT NULL, issue_date date, due_date date NOT NULL,
          paid_amount numeric(18,2) NOT NULL DEFAULT 0 CHECK (paid_amount >= 0), cancel_reason text);
        CREATE UNIQUE INDEX uq_invoices_number ON invoices(tenant_id, number) WHERE number IS NOT NULL;
        CREATE INDEX ix_invoices_status_due ON invoices(tenant_id, status, due_date);
        CREATE TABLE invoice_lines (id uuid PRIMARY KEY, invoice_id uuid NOT NULL REFERENCES invoices(id) ON DELETE CASCADE, description text NOT NULL,
          quantity numeric(18,4) NOT NULL CHECK (quantity > 0), unit_price numeric(18,4) NOT NULL CHECK (unit_price >= 0),
          discount_percent numeric(5,2) NOT NULL DEFAULT 0, tax_percent numeric(5,2) NOT NULL DEFAULT 0);
        CREATE TABLE invoice_series (tenant_id uuid NOT NULL, series text NOT NULL, year int NOT NULL, last_number bigint NOT NULL,
          PRIMARY KEY (tenant_id, series, year));
        CREATE TABLE payments (id uuid PRIMARY KEY, tenant_id uuid NOT NULL REFERENCES tenants(id), customer_id uuid NOT NULL REFERENCES customers(id),
          amount numeric(18,2) NOT NULL CHECK (amount > 0), currency char(3) NOT NULL, method text NOT NULL, reference text, received_on date NOT NULL);
        CREATE TABLE payment_allocations (id uuid PRIMARY KEY, payment_id uuid NOT NULL REFERENCES payments(id) ON DELETE CASCADE,
          invoice_id uuid NOT NULL REFERENCES invoices(id), amount numeric(18,2) NOT NULL CHECK (amount > 0));
        CREATE TABLE outbox_messages (id uuid PRIMARY KEY, tenant_id uuid, event_type text NOT NULL, payload jsonb NOT NULL,
          status text NOT NULL DEFAULT 'PENDING', attempts int NOT NULL DEFAULT 0, created_at timestamptz NOT NULL DEFAULT now(), published_at timestamptz);
        CREATE INDEX ix_outbox_pending ON outbox_messages(created_at) WHERE status = 'PENDING';
        CREATE TABLE processed_messages (message_id uuid NOT NULL, consumer text NOT NULL, PRIMARY KEY (message_id, consumer));
        CREATE TABLE audit_log (id bigserial PRIMARY KEY, tenant_id uuid, entity_type text NOT NULL, entity_id uuid NOT NULL,
          action text NOT NULL, actor_id uuid, created_at timestamptz NOT NULL DEFAULT now());
        """);

    protected override void Down(MigrationBuilder m) => m.Sql("""
        DROP TABLE audit_log, processed_messages, outbox_messages, payment_allocations, payments, invoice_series,
          invoice_lines, invoices, customers, refresh_tokens, users, tenants;
        """);
}
