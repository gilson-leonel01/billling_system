# ADR 0001 — Numeração sequencial sem falhas
A emissão bloqueia a linha (tenant, série) em `invoice_series` com `SELECT ... FOR UPDATE` na mesma transacção que grava a factura. Rollback não consome número.
