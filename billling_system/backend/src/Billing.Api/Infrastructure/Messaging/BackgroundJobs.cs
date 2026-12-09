using System.Text;
using Billing.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;

namespace Billing.Infrastructure.Messaging;

/// <summary>Publishes outbox rows to the "billing.events" exchange. At-least-once; MessageId = outbox id.</summary>
public sealed class OutboxPublisher(IServiceScopeFactory scopes, IConfiguration cfg, ILogger<OutboxPublisher> log) : BackgroundService
{
    private IConnection? _conn;

    private IModel Channel()
    {
        _conn ??= new ConnectionFactory { HostName = cfg["RabbitMq:Host"], UserName = cfg["RabbitMq:User"], Password = cfg["RabbitMq:Password"] }.CreateConnection();
        var ch = _conn.CreateModel();
        ch.ExchangeDeclare("billing.events", ExchangeType.Topic, durable: true);
        ch.QueueDeclare("billing.notifications.dlq", durable: true, exclusive: false, autoDelete: false);
        ch.QueueDeclare("billing.notifications", durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object> { ["x-dead-letter-exchange"] = "", ["x-dead-letter-routing-key"] = "billing.notifications.dlq" });
        ch.QueueBind("billing.notifications", "billing.events", "#");
        return ch;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var batch = await db.Outbox.FromSqlRaw("SELECT * FROM outbox_messages WHERE status='PENDING' ORDER BY created_at LIMIT 50 FOR UPDATE SKIP LOCKED").ToListAsync(ct);
                if (batch.Count > 0)
                {
                    using var ch = Channel();
                    foreach (var m in batch)
                    {
                        try
                        {
                            var props = ch.CreateBasicProperties(); props.MessageId = m.Id.ToString(); props.Persistent = true; props.ContentType = "application/json";
                            ch.BasicPublish("billing.events", m.EventType, props, Encoding.UTF8.GetBytes(m.Payload));
                            m.Status = "PUBLISHED"; m.PublishedAt = DateTimeOffset.UtcNow;
                        }
                        catch (Exception ex) { m.Attempts++; if (m.Attempts >= 10) m.Status = "DEAD"; log.LogWarning(ex, "outbox_publish_failed {Id}", m.Id); }
                    }
                    await db.SaveChangesAsync(ct);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested) { log.LogWarning(ex, "outbox_loop_error"); }
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
    }

    public override void Dispose() { _conn?.Dispose(); base.Dispose(); }
}

/// <summary>Daily at 01:00 UTC: marks overdue invoices of every tenant (events go to the outbox).</summary>
public sealed class OverdueInvoicesJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OverdueInvoicesJob> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var now = clock.GetUtcNow();
            var next = now.Date.AddDays(1).AddHours(1);
            await Task.Delay(next - now.UtcDateTime, ct);
            await RunOnce(ct);
        }
    }

    public async Task<int> RunOnce(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = clock.GetUtcNow(); var today = DateOnly.FromDateTime(now.UtcDateTime);
        var candidates = await db.Invoices.IgnoreQueryFilters().Include(i => i.Lines)
            .Where(i => (i.Status == Domain.Aggregates.InvoiceStatus.Issued || i.Status == Domain.Aggregates.InvoiceStatus.PartiallyPaid) && i.DueDate < today)
            .ToListAsync(ct);
        var n = candidates.Count(i => i.MarkOverdue(today, now));
        await db.SaveChangesAsync(ct);
        log.LogInformation("overdue_job_done marked={Count}", n);
        return n;
    }
}
