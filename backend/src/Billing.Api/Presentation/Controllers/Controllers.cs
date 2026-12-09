using Billing.Application.Customers;
using Billing.Application.Invoices;
using Billing.Application.Payments;
using Billing.Application.Reports;
using Billing.Infrastructure.Database;
using Billing.Infrastructure.Security;
using Billing.Presentation.Middlewares;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace Billing.Presentation.Controllers;

[ApiController, Route("health"), AllowAnonymous]
public sealed class HealthController(AppDbContext db) : ControllerBase
{
    [HttpGet("live")] public IActionResult Live() => Ok(new { status = "UP" });
    [HttpGet("ready")]
    public async Task<IActionResult> Ready(CancellationToken ct) =>
        await db.Database.CanConnectAsync(ct) ? Ok(new { status = "UP", db = "UP" }) : StatusCode(503, new { status = "DOWN", db = "DOWN" });
}

public sealed record RegisterRequest(string TenantName, string TenantSlug, string Email, string Password, string Name);
public sealed record LoginRequest(string TenantSlug, string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);

[ApiController, Route("api/v1/auth"), AllowAnonymous, EnableRateLimiting("auth")]
public sealed class AuthController(IAuthService auth) : ApiController
{
    [HttpPost("register")] public async Task<IActionResult> Register(RegisterRequest r, CancellationToken ct) => Reply(await auth.Register(r.TenantName, r.TenantSlug, r.Email, r.Password, r.Name, ct), 201);
    [HttpPost("login")] public async Task<IActionResult> Login(LoginRequest r, CancellationToken ct) => Reply(await auth.Login(r.TenantSlug, r.Email, r.Password, ct));
    [HttpPost("refresh")] public async Task<IActionResult> Refresh(RefreshRequest r, CancellationToken ct) => Reply(await auth.Refresh(r.RefreshToken, ct));
    [HttpPost("logout")] public async Task<IActionResult> Logout(RefreshRequest r, CancellationToken ct) { await auth.Logout(r.RefreshToken, ct); return NoContent(); }
}

[ApiController, Route("api/v1/tenants"), Authorize]
public sealed class TenantsController(AppDbContext db, Application.Common.ICurrentUser user) : ControllerBase
{
    [HttpGet("current")]
    public async Task<IActionResult> Current(CancellationToken ct) =>
        Ok(await db.Tenants.Where(t => t.Id == user.TenantId).Select(t => new { t.Id, t.Name, t.Slug, t.Currency }).FirstAsync(ct));
}

[ApiController, Route("api/v1/customers"), Authorize]
public sealed class CustomersController(ISender mediator) : ApiController
{
    [HttpGet] public Task<Application.Common.Page<CustomerDto>> List(int page = 0, int size = 20, string? q = null, string? sort = null, CancellationToken ct = default) => mediator.Send(new ListCustomers(page, size, q, sort), ct);
    [HttpGet("{id:guid}")] public async Task<IActionResult> Get(Guid id, CancellationToken ct) => Reply(await mediator.Send(new GetCustomer(id), ct));
    [HttpPost, Authorize("Write")] public async Task<IActionResult> Create(CreateCustomer c, CancellationToken ct) => Reply(await mediator.Send(c, ct), 201);
    [HttpPut("{id:guid}"), Authorize("Write")] public async Task<IActionResult> Update(Guid id, UpdateCustomer c, CancellationToken ct) => Reply(await mediator.Send(c with { Id = id }, ct));
    [HttpDelete("{id:guid}"), Authorize("Admin")] public async Task<IActionResult> Delete(Guid id, CancellationToken ct) => Reply(await mediator.Send(new DeleteCustomer(id), ct), 204);
}

public sealed record CancelRequest(string Reason);

[ApiController, Route("api/v1/invoices"), Authorize]
public sealed class InvoicesController(ISender mediator) : ApiController
{
    [HttpGet] public Task<Application.Common.Page<InvoiceDto>> List(int page = 0, int size = 20, string? status = null, Guid? customerId = null, CancellationToken ct = default) => mediator.Send(new ListInvoices(page, size, status, customerId), ct);
    [HttpGet("{id:guid}")] public async Task<IActionResult> Get(Guid id, CancellationToken ct) => Reply(await mediator.Send(new GetInvoice(id), ct));
    [HttpPost, Authorize("Write")] public async Task<IActionResult> Create(CreateInvoice c, CancellationToken ct) => Reply(await mediator.Send(c, ct), 201);
    [HttpPost("{id:guid}/issue"), Authorize("Write")] public async Task<IActionResult> Issue(Guid id, CancellationToken ct) => Reply(await mediator.Send(new IssueInvoice(id), ct));
    [HttpPost("{id:guid}/cancel"), Authorize("Write")] public async Task<IActionResult> Cancel(Guid id, CancelRequest r, CancellationToken ct) => Reply(await mediator.Send(new CancelInvoice(id, r.Reason), ct));
}

public sealed record AllocateRequest(List<AllocationInput> Allocations);

[ApiController, Route("api/v1/payments"), Authorize("Write")]
public sealed class PaymentsController(ISender mediator) : ApiController
{
    [HttpPost] public async Task<IActionResult> Create(CreatePayment c, CancellationToken ct) => Reply(await mediator.Send(c, ct), 201);
    [HttpPost("{id:guid}/allocate")] public async Task<IActionResult> Allocate(Guid id, AllocateRequest r, CancellationToken ct) => Reply(await mediator.Send(new AllocatePayment(id, r.Allocations), ct));
}

public sealed record ConfirmRequest(Guid CustomerId, Guid InvoiceId, decimal Amount, DateOnly Date, string Reference);

[ApiController, Route("api/v1/reconciliation"), Authorize("Write")]
public sealed class ReconciliationController(ISender mediator) : ApiController
{
    [HttpPost("import"), RequestSizeLimit(5_000_000)]
    public async Task<IActionResult> Import(IFormFile file, CancellationToken ct)
    {
        using var reader = new StreamReader(file.OpenReadStream());
        return Ok(await mediator.Send(new ImportStatement(await reader.ReadToEndAsync(ct)), ct));
    }

    /// <summary>Accepts a suggestion: registers a transfer payment and allocates it.</summary>
    [HttpPost("confirm")]
    public async Task<IActionResult> Confirm(ConfirmRequest r, CancellationToken ct) =>
        Reply(await mediator.Send(new CreatePayment(r.CustomerId, r.Amount, "Transfer", r.Reference, r.Date, new() { new(r.InvoiceId, r.Amount) }), ct), 201);
}

[ApiController, Route("api/v1/reports"), Authorize]
public sealed class ReportsController(ISender mediator) : ControllerBase
{
    [HttpGet("revenue")] public Task<IReadOnlyList<RevenueRow>> Revenue(DateOnly from, DateOnly to, CancellationToken ct) => mediator.Send(new RevenueReport(from, to), ct);
    [HttpGet("aging")] public Task<IReadOnlyList<AgingRow>> Aging(CancellationToken ct) => mediator.Send(new AgingReport(), ct);
    [HttpGet("top-customers")] public Task<IReadOnlyList<TopCustomerRow>> Top(int limit = 10, CancellationToken ct = default) => mediator.Send(new TopCustomersReport(limit), ct);
}
