using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Xunit;

namespace IntegrationTests;

/// <summary>The API over HTTP (in-memory host) against real SQL Server. Each test starts from empty tables.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class InvoiceApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly HttpClient _client = sql.Factory.CreateClient();

    public Task InitializeAsync() => sql.ResetAsync();
    public Task DisposeAsync() { _client.Dispose(); return Task.CompletedTask; }

    private const string SilverExample = """
        { "lines": [ { "sku": "PAPER-A4", "unitPrice": 4.00, "quantity": 60 },
                     { "sku": "PEN-BLUE", "unitPrice": 1.10, "quantity": 5 } ],
          "tier": "Silver", "couponCode": null, "country": "FR", "taxExempt": false }
        """;

    private Task<HttpResponseMessage> PostJson(string url, string json) =>
        _client.PostAsync(url, new StringContent(json, Encoding.UTF8, "application/json"));

    private static async Task<JsonElement> Body(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    [Fact]
    public async Task Calculate_returns_the_invoice_and_stores_nothing()
    {
        var response = await PostJson("/invoices/calculate", SilverExample);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await Body(response);
        Assert.Equal(245.50m, body.GetProperty("gross").GetDecimal());
        Assert.Equal(19.01m, body.GetProperty("discount").GetDecimal());
        Assert.Equal(271.79m, body.GetProperty("total").GetDecimal());
        Assert.Equal(0, await CountAsync("invoices"));
    }

    [Fact]
    public async Task Invalid_request_is_a_400_with_errors_by_rule()
    {
        var response = await PostJson("/invoices/calculate", """
            { "lines": [ { "sku": "A", "unitPrice": 1.005, "quantity": 0 } ], "tier": "Gold", "couponCode": "NOPE", "country": "DE", "taxExempt": false }
            """);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await Body(response)).GetProperty("errors");
        Assert.Equal(["R1c", "R1f", "R1g"], errors.EnumerateObject().Select(p => p.Name).Order().ToArray());
    }

    [Fact]
    public async Task Missing_lines_is_a_400_not_a_500()
    {
        var response = await PostJson("/invoices/calculate", """{ "tier": "Standard", "country": "DE", "taxExempt": false }""");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await Body(response)).GetProperty("errors").TryGetProperty("R1a", out _));
    }

    // Bug 02 (docs/bugs-found.md): an unreadable body gave 500 in Development and an empty 400 in Production.
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task Bug02_unreadable_body_is_a_400_with_problem_details_in_every_environment(string environment)
    {
        using var factory = sql.Factory.WithWebHostBuilder(b => b.UseEnvironment(environment));
        using var client = factory.CreateClient();
        var response = await client.PostAsync("/invoices/calculate",
            new StringContent(SilverExample.Replace("Silver", "Platinum"), Encoding.UTF8, "application/json"));
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"expected 400, got {(int)response.StatusCode}: {text}");
        Assert.Equal(400, JsonDocument.Parse(text).RootElement.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task Stored_invoice_matches_the_response_column_by_column()
    {
        var response = await PostJson("/invoices", SilverExample);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await Body(response);
        var id = body.GetProperty("id").GetInt32();
        Assert.Equal($"/invoices/{id}", response.Headers.Location?.OriginalString);
        var invoice = body.GetProperty("invoice");

        await using var connection = new SqlConnection(sql.ConnectionString);
        var row = await connection.QuerySingleAsync("SELECT * FROM dbo.invoices WHERE id = @id", new { id });
        Assert.Equal("Silver", (string)row.tier);
        Assert.Null((string?)row.coupon_code);
        Assert.Equal("FR", (string)row.country);
        Assert.False((bool)row.tax_exempt);
        Assert.Equal(invoice.GetProperty("gross").GetDecimal(), (decimal)row.gross);
        Assert.Equal(invoice.GetProperty("discount").GetDecimal(), (decimal)row.discount);
        Assert.Equal(invoice.GetProperty("discountCapped").GetBoolean(), (bool)row.discount_capped);
        Assert.Equal(invoice.GetProperty("couponMinimumNotMet").GetBoolean(), (bool)row.coupon_minimum_not_met);
        Assert.Equal(invoice.GetProperty("net").GetDecimal(), (decimal)row.net);
        Assert.Equal(invoice.GetProperty("taxRate").GetDecimal(), (decimal)row.tax_rate);
        Assert.Equal(invoice.GetProperty("tax").GetDecimal(), (decimal)row.tax);
        Assert.Equal(invoice.GetProperty("total").GetDecimal(), (decimal)row.total);

        var lines = (await connection.QueryAsync("SELECT * FROM dbo.invoice_lines WHERE invoice_id = @id ORDER BY line_no", new { id })).ToList();
        Assert.Equal(2, lines.Count);
        Assert.Equal(("PAPER-A4", 4.00m, 60), ((string)lines[0].sku, (decimal)lines[0].unit_price, (int)lines[0].quantity));
        Assert.Equal(("PEN-BLUE", 1.10m, 5), ((string)lines[1].sku, (decimal)lines[1].unit_price, (int)lines[1].quantity));
    }

    [Fact]
    public async Task Get_returns_what_post_returned()
    {
        var posted = await Body(await PostJson("/invoices", SilverExample));
        var id = posted.GetProperty("id").GetInt32();
        var fetched = await Body(await _client.GetAsync($"/invoices/{id}"));
        Assert.Equal(posted.GetProperty("invoice").ToString(), fetched.GetProperty("invoice").ToString());
    }

    [Fact]
    public async Task Get_unknown_invoice_is_404()
    {
        var response = await _client.GetAsync("/invoices/999999");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_invoice_stores_nothing()
    {
        var response = await PostJson("/invoices", SilverExample.Replace("\"quantity\": 60", "\"quantity\": 0"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, await CountAsync("invoices"));
        Assert.Equal(0, await CountAsync("invoice_lines"));
    }

    [Fact]
    public async Task Each_test_starts_from_empty_tables_with_ids_from_1()
    {
        // Respawn with reseed: whichever order the tests run in, the first invoice here is id 1.
        var body = await Body(await PostJson("/invoices", SilverExample));
        Assert.Equal(1, body.GetProperty("id").GetInt32());
        Assert.Equal(1, await CountAsync("invoices"));
    }

    [Fact]
    public async Task Price_with_a_trailing_zero_and_unicode_sku_round_trip()
    {
        var response = await PostJson("/invoices", """
            { "lines": [ { "sku": "Kaffee-Ü-é-☕", "unitPrice": 1.500, "quantity": 2 } ], "tier": "Standard", "couponCode": " tenoff ", "country": "de", "taxExempt": true }
            """);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await using var connection = new SqlConnection(sql.ConnectionString);
        var line = await connection.QuerySingleAsync("SELECT sku, unit_price FROM dbo.invoice_lines");
        Assert.Equal("Kaffee-Ü-é-☕", (string)line.sku);
        Assert.Equal(1.50m, (decimal)line.unit_price);
        var invoice = await connection.QuerySingleAsync("SELECT coupon_code, country, coupon_minimum_not_met FROM dbo.invoices");
        Assert.Equal("TENOFF", (string)invoice.coupon_code);
        Assert.Equal("DE", (string)invoice.country);
        Assert.True((bool)invoice.coupon_minimum_not_met);   // 3.00 is below the 30.00 minimum
    }

    [Fact]
    public async Task Largest_allowed_invoice_fits_the_money_columns()
    {
        // R1j: 100 lines x 10,000 x 1,000,000.00 = 10^12, inside decimal(18,2).
        var lines = string.Join(",", Enumerable.Range(1, 100).Select(i => $$"""{ "sku": "S{{i}}", "unitPrice": 1000000.00, "quantity": 10000 }"""));
        var response = await PostJson("/invoices", $$"""{ "lines": [{{lines}}], "tier": "Gold", "couponCode": "SPRING20", "country": "GB", "taxExempt": false }""");
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var invoice = (await Body(response)).GetProperty("invoice");
        Assert.Equal(1_000_000_000_000.00m, invoice.GetProperty("gross").GetDecimal());
        Assert.True(invoice.GetProperty("discountCapped").GetBoolean());
    }

    private async Task<int> CountAsync(string table)
    {
        await using var connection = new SqlConnection(sql.ConnectionString);
        return await connection.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM dbo.{table}");
    }
}
