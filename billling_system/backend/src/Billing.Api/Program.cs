using Billing.Infrastructure.Configuration;

var builder = WebApplication.CreateBuilder(args);
builder.AddBilling();
var app = builder.Build();
app.UseBilling();
app.Run();

public partial class Program { }
