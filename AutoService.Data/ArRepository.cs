using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AutoService.Data
{
    public interface IArRepository
    {
        Task<CustomerInvoiceDto> CreateCustomerInvoiceAsync(CustomerInvoiceCreate dto, CancellationToken ct = default);
        Task ApplyCustomerPaymentAsync(Guid customerPaymentId, CancellationToken ct = default);
    }

    public sealed class ArRepository : IArRepository
    {
        private readonly ISqlRunner _sql;
        public ArRepository(ISqlRunner sql) => _sql = sql;

        public async Task<CustomerInvoiceDto> CreateCustomerInvoiceAsync(
            CustomerInvoiceCreate dto, CancellationToken ct = default)
        {
            return await _sql.WithTransactionAsync(async tx =>
            {
                // 0) Выясняем, как на самом деле названы нужные колонки в БАЗОВОЙ таблице
                const string colsSql = @"
SELECT lower(column_name) 
FROM information_schema.columns
WHERE table_schema='doc' AND table_name='customerinvoice';";

                var colList = (await _sql.QueryAsync<string>(colsSql, tx: tx, ct: ct)).ToArray();
                var has = new Func<string, bool>(n => colList.Contains(n.ToLower()));

                // Маппинг с «запасными» именами
                string COL_ID = has("custinvid") ? "custinvid" : "customerinvoiceid";
                string COL_NUM = has("invnumber") ? "invnumber" : (has("invoicenumber") ? "invoicenumber" : throw new InvalidOperationException("Колонка номера счета не найдена"));
                string COL_DATE = has("invdate") ? "invdate" : (has("invoicedate") ? "invoicedate" : throw new InvalidOperationException("Колонка даты счета не найдена"));
                string COL_TOTAL = has("totalamount") ? "totalamount" : (has("amounttotal") ? "amounttotal" : "total");
                string COL_TAX = has("taxamount") ? "taxamount" : (has("amounttax") ? "amounttax" : "tax");
                string COL_STAT = has("status") ? "status" : "state";
                string COL_NOTES = has("notes") ? "notes" : (has("comment") ? "comment" : "notes");
                string COL_CUST = has("customerid") ? "customerid" : "custid";
                string COL_WO = has("woid") ? "woid" : "workorderid";

                // 1) Считаем суммы по наряду (работы/запчасти + налог построчно)
                const string sumsSql = @"
WITH labor AS (
  SELECT
    COALESCE(sum(l.""LineTotal""),0)::numeric(18,2) AS amount,
    COALESCE(sum(ref.tax_calc(s.taxrateid, l.""LineTotal"")),0)::numeric(18,2) AS tax
  FROM doc.""WOLabor"" l
  JOIN ref.serviceoperation s ON s.serviceid = l.""ServiceID""
  WHERE l.""WOID"" = @WOId
),
parts AS (
  SELECT
    COALESCE(sum(p.""LineTotal""),0)::numeric(18,2) AS amount,
    COALESCE(sum(ref.tax_calc(pr.taxrateid, p.""LineTotal"")),0)::numeric(18,2) AS tax
  FROM doc.""WOPart"" p
  JOIN ref.part pr ON pr.partid = p.""PartID""
  WHERE p.""WOID"" = @WOId
)
SELECT
  (labor.amount + parts.amount) AS total,
  (labor.tax + parts.tax)       AS tax
FROM labor, parts;";

                var sm = await _sql.QuerySingleAsync<(decimal total, decimal tax)>(
                    sumsSql, new { dto.WOId }, tx: tx, ct: ct);

                // 2) Вставляем в БАЗОВУЮ таблицу doc.customerinvoice с реальными именами колонок
                string insSql = $@"
INSERT INTO doc.customerinvoice
  ({COL_ID}, {COL_CUST}, {COL_WO},
   {COL_NUM}, {COL_DATE},
   {COL_TOTAL}, {COL_TAX},
   {COL_STAT}, {COL_NOTES})
VALUES
  (COALESCE(@CustInvId, gen_random_uuid()),
   @CustomerId, @WOId,
   COALESCE(@InvNumber,
            format('INV-%s-%s',
                   to_char(COALESCE(@InvDate, CURRENT_DATE),'YYYYMMDD'),
                   lpad((floor(random()*100000))::int::text,5,'0'))),
   COALESCE(@InvDate, CURRENT_DATE),
   @TotalAmount, @TaxAmount,
   COALESCE(@Status,'Open'),
   @Notes)
RETURNING
  {COL_ID}    AS ""CustInvId"",
  {COL_CUST}  AS ""CustomerId"",
  {COL_WO}    AS ""WOId"",
  {COL_NUM}   AS ""InvNumber"",
  {COL_DATE}  AS ""InvDate"",
  {COL_TOTAL} AS ""TotalAmount"",
  {COL_TAX}   AS ""TaxAmount"",
  {COL_STAT}  AS ""Status"",
  {COL_NOTES} AS ""Notes"";";

                var inv = await _sql.QuerySingleAsync<CustomerInvoiceDto>(
                    insSql,
                    new
                    {
                        dto.CustInvId,
                        dto.CustomerId,
                        dto.WOId,
                        dto.InvNumber,
                        dto.InvDate,
                        dto.Status,
                        dto.Notes,
                        TotalAmount = sm.total,
                        TaxAmount = sm.tax
                    },
                    tx: tx,
                    ct: ct
                );

                return inv;
            });
        }

        public Task ApplyCustomerPaymentAsync(Guid customerPaymentId, CancellationToken ct = default)
            => _sql.ExecuteProcAsync("doc.ar_apply_payment", new { p_pay = customerPaymentId }, ct: ct);
    }

    public sealed record CustomerInvoiceCreate(
        Guid? CustInvId,
        Guid CustomerId,
        Guid WOId,
        string? InvNumber,
        DateTime? InvDate,
        string? Status,
        string? Notes);

    public sealed record CustomerInvoiceDto(
        Guid CustInvId, Guid CustomerId, Guid WOId,
        string InvNumber, DateTime InvDate,
        decimal TotalAmount, decimal TaxAmount,
        string Status, string? Notes);
}
