# Billing

Facturação e cobranças multi-tenant para PMEs. .NET 8 · PostgreSQL 16 · Redis · RabbitMQ (outbox) · Nuxt 3.

## Arranque
```bash
cp .env.example .env
make up
# Frontend: http://localhost:3000   API/Swagger: http://localhost:5001/swagger
```
A API aplica as migrações EF no arranque.

## Arquitectura
`Billing.Api/{Presentation,Application,Domain,Infrastructure}` — DDD + CQRS com MediatR; regras verificadas por NetArchTest.

## Percurso E2E
registar → criar cliente → criar factura → emitir → pagar → relatório.

## Regras chave
- Numeração sem falhas por tenant/série: linha de `invoice_series` bloqueada (`FOR UPDATE`) na emissão.
- Factura emitida é imutável; só se anula, com motivo.
- Moeda por tenant (default AOA).
