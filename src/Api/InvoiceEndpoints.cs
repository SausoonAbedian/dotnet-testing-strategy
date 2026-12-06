using Calculations;

namespace Api;

public static class InvoiceEndpoints
{
    public static void MapInvoiceEndpoints(this IEndpointRouteBuilder app)
    {
        // Pure: library only, no data access. Project 2 copies this endpoint together with src/Calculations.
        app.MapPost("/invoices/calculate", (InvoiceRequest request, InvoiceCalculator calculator) =>
            Calculate(request, calculator, result => TypedResults.Ok(result)));

        // Calculates, then stores the invoice and its lines in one transaction.
        app.MapPost("/invoices", async (InvoiceRequest request, InvoiceCalculator calculator, InvoiceStore store, CancellationToken ct) =>
        {
            InvoiceResult result;
            try { result = calculator.Calculate(Normalize(request)); }
            catch (InvoiceValidationException ex) { return Invalid(ex); }
            var id = await store.InsertAsync(Normalize(request), result, ct);
            return TypedResults.Created($"/invoices/{id}", new StoredInvoice(id, result));
        });

        app.MapGet("/invoices/{id:int}", async (int id, InvoiceStore store, CancellationToken ct) =>
            await store.GetAsync(id, ct) is { } invoice ? Results.Ok(invoice) : Results.NotFound());
    }

    private static IResult Calculate(InvoiceRequest request, InvoiceCalculator calculator, Func<InvoiceResult, IResult> ok)
    {
        try { return ok(calculator.Calculate(Normalize(request))); }
        catch (InvoiceValidationException ex) { return Invalid(ex); }
    }

    /// <summary>JSON with "lines" missing binds as null; treat it as no lines so R1a reports it as a 400.</summary>
    private static InvoiceRequest Normalize(InvoiceRequest request) =>
        request with { Lines = request.Lines ?? [], Country = (request.Country ?? "").ToUpperInvariant() };

    private static IResult Invalid(InvoiceValidationException ex) =>
        TypedResults.ValidationProblem(ex.Errors
            .GroupBy(e => e.Rule)
            .ToDictionary(g => g.Key, g => g.Select(e => e.Message).ToArray()));
}

public sealed record StoredInvoice(int Id, InvoiceResult Invoice);
