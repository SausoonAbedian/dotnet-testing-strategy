-- Invoices stored by POST /invoices. Applied by the integration-test fixture and by docker-compose for local runs.
-- Every money column is decimal(18,2): the calculator returns values already rounded to 2 decimals, so SQL Server
-- never rounds them a second time (the round-trip integration test checks this column by column).
IF OBJECT_ID('dbo.invoice_lines') IS NOT NULL DROP TABLE dbo.invoice_lines;
IF OBJECT_ID('dbo.invoices') IS NOT NULL DROP TABLE dbo.invoices;

CREATE TABLE dbo.invoices (
    id                      int IDENTITY(1,1) NOT NULL CONSTRAINT pk_invoices PRIMARY KEY,
    created_at              datetime2(3)  NOT NULL CONSTRAINT df_invoices_created_at DEFAULT SYSUTCDATETIME(),
    tier                    varchar(10)   NOT NULL,
    coupon_code             varchar(20)   NULL,
    country                 char(2)       NOT NULL,
    tax_exempt              bit           NOT NULL,
    gross                   decimal(18,2) NOT NULL,
    discount                decimal(18,2) NOT NULL,
    discount_capped         bit           NOT NULL,
    coupon_minimum_not_met  bit           NOT NULL,
    net                     decimal(18,2) NOT NULL,
    tax_rate                decimal(5,4)  NOT NULL,
    tax                     decimal(18,2) NOT NULL,
    total                   decimal(18,2) NOT NULL,
    CONSTRAINT ck_invoices_amounts CHECK (gross >= 0 AND discount >= 0 AND net = gross - discount AND total = net + tax)
);

CREATE TABLE dbo.invoice_lines (
    invoice_id  int           NOT NULL CONSTRAINT fk_invoice_lines_invoice REFERENCES dbo.invoices (id) ON DELETE CASCADE,
    line_no     int           NOT NULL,
    sku         nvarchar(50)  NOT NULL,
    unit_price  decimal(18,2) NOT NULL,
    quantity    int           NOT NULL CONSTRAINT ck_invoice_lines_quantity CHECK (quantity BETWEEN 1 AND 10000),
    CONSTRAINT pk_invoice_lines PRIMARY KEY (invoice_id, line_no)
);
