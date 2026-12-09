using Billing.Application.Common;
using Billing.Domain.Aggregates;
using Billing.Domain.Common;
using Billing.Domain.ValueObjects;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Billing.Application.Customers;

public sealed record AddressDto(string Line1, string? Line2, string City, string Country);
public sealed record CustomerDto(Guid Id, string Name, string TaxId, string? Email, string? Phone, AddressDto Address, uint Version);

public sealed record CreateCustomer(string Name, string TaxId, string? Email, string? Phone, AddressDto Address) : IRequest<Result<CustomerDto>>;
public sealed record UpdateCustomer(Guid Id, string Name, string? Email, string? Phone, AddressDto Address, uint Version) : IRequest<Result<CustomerDto>>;
public sealed record DeleteCustomer(Guid Id) : IRequest<Result<bool>>;
public sealed record GetCustomer(Guid Id) : IRequest<Result<CustomerDto>>;
public sealed record ListCustomers(int Page, int Size, string? Q, string? Sort) : IRequest<Page<CustomerDto>>;

public sealed class CreateCustomerValidator : AbstractValidator<CreateCustomer>
{
    public CreateCustomerValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.TaxId).NotEmpty().Matches("^[A-Za-z0-9]{6,20}$").WithMessage("NIF inválido");
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrEmpty(x.Email));
        RuleFor(x => x.Address).NotNull();
        RuleFor(x => x.Address.Line1).NotEmpty().When(x => x.Address is not null);
        RuleFor(x => x.Address.City).NotEmpty().When(x => x.Address is not null);
        RuleFor(x => x.Address.Country).NotEmpty().When(x => x.Address is not null);
    }
}

internal static class CustomerMap
{
    public static CustomerDto ToDto(this Customer c) => new(c.Id, c.Name, c.TaxId.Value, c.Email?.Value, c.Phone,
        new AddressDto(c.Address.Line1, c.Address.Line2, c.Address.City, c.Address.Country), c.Version);
    public static Address ToVo(this AddressDto a) => new(a.Line1, a.Line2, a.City, a.Country);
}

public sealed class CustomerHandlers(IAppDbContext db, ICurrentUser user, TimeProvider clock) :
    IRequestHandler<CreateCustomer, Result<CustomerDto>>, IRequestHandler<UpdateCustomer, Result<CustomerDto>>,
    IRequestHandler<DeleteCustomer, Result<bool>>, IRequestHandler<GetCustomer, Result<CustomerDto>>,
    IRequestHandler<ListCustomers, Page<CustomerDto>>
{
    public async Task<Result<CustomerDto>> Handle(CreateCustomer r, CancellationToken ct)
    {
        var tax = new TaxId(r.TaxId);
        if (await db.Customers.AnyAsync(c => c.TaxId == tax && c.DeletedAt == null, ct))
            return Result<CustomerDto>.Fail("CUSTOMER_TAXID_DUPLICATE", "NIF já registado");
        var c = Customer.Create(user.TenantId, r.Name, tax, string.IsNullOrEmpty(r.Email) ? null : new Email(r.Email), r.Phone, r.Address.ToVo());
        db.Customers.Add(c);
        await db.SaveChangesAsync(ct);
        return Result<CustomerDto>.Ok(c.ToDto());
    }

    public async Task<Result<CustomerDto>> Handle(UpdateCustomer r, CancellationToken ct)
    {
        var c = await db.Customers.FirstOrDefaultAsync(x => x.Id == r.Id && x.DeletedAt == null, ct);
        if (c is null) return Result<CustomerDto>.Fail("CUSTOMER_NOT_FOUND", "Cliente não encontrado");
        if (c.Version != r.Version) return Result<CustomerDto>.Fail("VERSION_CONFLICT", "Versão desactualizada");
        c.Update(r.Name, string.IsNullOrEmpty(r.Email) ? null : new Email(r.Email), r.Phone, r.Address.ToVo());
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Result<CustomerDto>.Fail("VERSION_CONFLICT", "Versão desactualizada"); }
        return Result<CustomerDto>.Ok(c.ToDto());
    }

    public async Task<Result<bool>> Handle(DeleteCustomer r, CancellationToken ct)
    {
        var c = await db.Customers.FirstOrDefaultAsync(x => x.Id == r.Id && x.DeletedAt == null, ct);
        if (c is null) return Result<bool>.Fail("CUSTOMER_NOT_FOUND", "Cliente não encontrado");
        c.Delete(clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }

    public async Task<Result<CustomerDto>> Handle(GetCustomer r, CancellationToken ct)
    {
        var c = await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.Id && x.DeletedAt == null, ct);
        return c is null ? Result<CustomerDto>.Fail("CUSTOMER_NOT_FOUND", "Cliente não encontrado") : Result<CustomerDto>.Ok(c.ToDto());
    }

    public async Task<Page<CustomerDto>> Handle(ListCustomers r, CancellationToken ct)
    {
        var q = db.Customers.AsNoTracking().Where(c => c.DeletedAt == null);
        if (!string.IsNullOrWhiteSpace(r.Q)) q = q.Where(c => EF.Functions.ILike(c.Name, $"%{r.Q}%"));
        q = r.Sort switch
        {
            "name,desc" => q.OrderByDescending(c => c.Name),
            _ => q.OrderBy(c => c.Name)
        };
        var page = await Page<Customer>.From(q, r.Page, r.Size, ct);
        return new Page<CustomerDto>(page.Items.Select(c => c.ToDto()).ToList(), page.Meta);
    }
}
