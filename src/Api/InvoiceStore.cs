using Calculations;
using Dapper;
using Microsoft.Data.SqlClient;

namespace Api;

/// <summary>Stores and reads invoices with Dapper. Schema: sql/schema.sql.</summary>
public sealed class InvoiceStore(string connectionString)
{
    public async Task<int> InsertAsync(InvoiceRequest request, InvoiceResult r, CancellationToken ct)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = connection.BeginTransaction();

        var id = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO dbo.invoices (tier, coupon_code, country, tax_exempt, gross, discount, discount_capped,
                                      coupon_minimum_not_met, net, tax_rate, tax, total)
            OUTPUT INSERTED.id
            VALUES (@Tier, @CouponCode, @Country, @TaxExempt, @Gross, @Discount, @DiscountCapped,
                    @CouponMinimumNotMet, @Net, @TaxRate, @Tax, @Total);
            """, new
        {
            Tier = request.Tier.ToString(),
            CouponCode = string.IsNullOrWhiteSpace(request.CouponCode) ? null : request.CouponCode.Trim().ToUpperInvariant(),
            request.Country,
            request.TaxExempt,
            r.Gross, r.Discount, r.DiscountCapped, r.CouponMinimumNotMet, r.Net, r.TaxRate, r.Tax, r.Total,
        }, transaction, cancellationToken: ct));

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.invoice_lines (invoice_id, line_no, sku, unit_price, quantity)
            VALUES (@InvoiceId, @LineNo, @Sku, @UnitPrice, @Quantity);
            """, request.Lines.Select((l, i) => new { InvoiceId = id, LineNo = i + 1, l.Sku, l.UnitPrice, l.Quantity }),
            transaction, cancellationToken: ct));

        await transaction.CommitAsync(ct);
        return id;
    }

    public async Task<StoredInvoice?> GetAsync(int id, CancellationToken ct)
    {
        await using var connection = new SqlConnection(connectionString);
        var row = await connection.QuerySingleOrDefaultAsync<InvoiceRow>(new CommandDefinition("""
            SELECT gross, discount, discount_capped AS DiscountCapped, coupon_minimum_not_met AS CouponMinimumNotMet,
                   net, tax_rate AS TaxRate, tax, total
            FROM dbo.invoices WHERE id = @id;
            """, new { id }, cancellationToken: ct));
        return row is null ? null : new StoredInvoice(id, new InvoiceResult(row.Gross, row.Discount, row.DiscountCapped,
            row.CouponMinimumNotMet, row.Net, row.TaxRate, row.Tax, row.Total));
    }

    private sealed record InvoiceRow(decimal Gross, decimal Discount, bool DiscountCapped, bool CouponMinimumNotMet,
        decimal Net, decimal TaxRate, decimal Tax, decimal Total);
}
