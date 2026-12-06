using System.Text.Json.Serialization;
using Api;
using Calculations;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSingleton<ITaxRateProvider, StaticTaxRates>();
builder.Services.AddSingleton<InvoiceCalculator>();
builder.Services.AddSingleton(_ => new InvoiceStore(
    builder.Configuration.GetConnectionString("Invoices")
    ?? throw new InvalidOperationException("Connection string 'Invoices' is not set.")));
builder.Services.AddProblemDetails();
// Bug 02: a body that cannot be read (for example "tier": "Platinum") gave 500 in Development and an empty 400 in
// Production. Always throw, and let the exception handler use the exception's own status code: 400 with problem
// details in every environment.
builder.Services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);

var app = builder.Build();
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
});
app.MapInvoiceEndpoints();
app.Run();

/// <summary>Visible to WebApplicationFactory in the integration tests.</summary>
public partial class Program;
