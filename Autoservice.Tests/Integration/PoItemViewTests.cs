using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using NUnit.Framework;
using Npgsql;

namespace Autoservice.Tests
{
    [TestFixture]
    public class PoItemViewTests : TestBase
    {
        /// <summary>
        /// Создает черновой заказ поставщику с двумя строками (LineNo = 2 и 1),
        /// возвращает его poid.
        /// Делается админом, чтобы не упереться в права.
        /// </summary>
        private static async Task<Guid> CreatePoWithTwoItemsAsync()
        {
            // берём любого сотрудника админом (Марии может не хватать прав селектить из ref.employee)
            var emp = await Db.WithAdmin(c =>
                c.ExecuteScalarAsync<Guid>(@"SELECT employeeid FROM ref.employee LIMIT 1"));

            var poid = await Db.WithAdmin(c => c.ExecuteScalarAsync<Guid>(
                @"
        INSERT INTO doc.purchaseorder
          (poid, ponumber, podate, status, supplierid, createdby_employeeid, notes)
        VALUES (
          gen_random_uuid(),
          'PO-TEST-'||replace(gen_random_uuid()::text,'-',''), -- уникально
          current_date, 'Draft',
          (SELECT supplierid FROM ref.supplier LIMIT 1),
          @emp,
          'autotest'
        )
        RETURNING poid;", new { emp }));

            await Db.WithAdmin(c => c.ExecuteAsync(
                @"
        INSERT INTO doc.poitem(poitemid, poid, lineno, partid, qtyordered, unitprice)
        VALUES 
          (gen_random_uuid(), @poid, 2, (SELECT partid FROM ref.part LIMIT 1),        1, 10),
          (gen_random_uuid(), @poid, 1, (SELECT partid FROM ref.part OFFSET 1 LIMIT 1), 2, 20);
        ", new { poid }));

            return poid;
        }

        [Test]
        public async Task POItem_Select_By_POID_Returns_Columns_And_Sorted_By_LineNo()
        {
            var poid = await CreatePoWithTwoItemsAsync();

            var rows = (await Db.WithApp(c => c.QueryAsync(
                @"SELECT ""POItemID"",""POID"",""LineNo"",""PartID"",""QtyOrdered"",""UnitPrice""
                  FROM doc.""POItem""
                  WHERE ""POID""=@poid
                  ORDER BY ""LineNo""", new { poid }))).ToList();

            Assert.That(rows, Is.Not.Empty, "doc.\"POItem\" должен возвращать строки");
            var lineNos = rows.Select(r => (int)r.LineNo).ToArray();
            Assert.That(lineNos, Is.EqualTo(lineNos.OrderBy(x => x).ToArray()),
                "Строки POItem должны сортироваться по LineNo по возрастанию");
        }

        [Test]
        public async Task POItem_Delete_By_POID_Deletes_Underlying_Rows()
        {
            var poid = await CreatePoWithTwoItemsAsync();

            var before = await Db.WithAdmin(c => c.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM doc.poitem WHERE poid=@poid", new { poid }));

            var affected = await Db.WithApp(c => c.ExecuteAsync(
                @"DELETE FROM doc.""POItem"" WHERE ""POID""=@poid", new { poid }));

            var after = await Db.WithAdmin(c => c.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM doc.poitem WHERE poid=@poid", new { poid }));

            // через RULE удаление идёт построчно
            Assert.That(affected, Is.GreaterThanOrEqualTo(before));
            Assert.That(after, Is.EqualTo(0));
        }

        [Test]
        public async Task Maria_Has_Grants_On_PurchaseOrder_View()
        {
            // простая проверка SELECT
            await Db.WithApp(c => c.ExecuteAsync(@"SELECT 1 FROM doc.""PurchaseOrder"" LIMIT 1"));

            var emp = await Db.WithAdmin(c =>
                c.ExecuteScalarAsync<Guid>(@"SELECT employeeid FROM ref.employee LIMIT 1"));

            var ponumber = "PO-UT-" + Guid.NewGuid().ToString("N");

            // INSERT (без TotalAmount, но с обязательными полями)
            var poid = await Db.WithApp(c => c.ExecuteScalarAsync<Guid>(
                @"
        INSERT INTO doc.""PurchaseOrder""
          (""PONumber"",""PODate"",""Status"",""SupplierID"",""CreatedBy_EmployeeID"",""Notes"")
        VALUES
          (@pon,@dt,'Draft',(SELECT supplierid FROM ref.supplier LIMIT 1),@emp,'autotest')
        RETURNING ""POID"";",
                new { pon = ponumber, dt = DateTime.UtcNow.Date, emp }));

            Assert.That(poid, Is.Not.EqualTo(Guid.Empty));

            // UPDATE
            var upd = await Db.WithApp(c => c.ExecuteAsync(
                @"UPDATE doc.""PurchaseOrder"" SET ""Notes""='autotest-upd' WHERE ""POID""=@poid", new { poid }));
            Assert.That(upd, Is.EqualTo(1));

            // DELETE
            var del = await Db.WithApp(c => c.ExecuteAsync(
                @"DELETE FROM doc.""PurchaseOrder"" WHERE ""POID""=@poid", new { poid }));
            Assert.That(del, Is.EqualTo(1));
        }

        [Test]
        public async Task PurchaseOrder_TotalAmount_Equals_Sum_Of_Items()
        {
            // любой сотрудник для обязательного CreatedBy_EmployeeID
            var emp = await Db.WithAdmin(c =>
                c.ExecuteScalarAsync<Guid>(@"SELECT employeeid FROM ref.employee LIMIT 1"));

            // создаём PO без TotalAmount (его должна посчитать БД)
            var poid = await Db.WithApp(c => c.ExecuteScalarAsync<Guid>(
                @"
        INSERT INTO doc.""PurchaseOrder""
          (""PONumber"",""PODate"",""Status"",""SupplierID"",""CreatedBy_EmployeeID"",""Notes"")
        VALUES
          (@pon, current_date,'Draft',
           (SELECT supplierid FROM ref.supplier LIMIT 1), @emp, 'ta-test')
        RETURNING ""POID"";",
                new { pon = "PO-TA-" + Guid.NewGuid().ToString("N"), emp }));

            // добавляем две строки в базовую таблицу
            const int q1 = 2, q2 = 1;
            const decimal p1 = 10m, p2 = 20m;
            await Db.WithAdmin(c => c.ExecuteAsync(
                @"
        INSERT INTO doc.poitem(poitemid, poid, lineno, partid, qtyordered, unitprice)
        VALUES
          (gen_random_uuid(), @poid, 1, (SELECT partid FROM ref.part LIMIT 1),        @q1, @p1),
          (gen_random_uuid(), @poid, 2, (SELECT partid FROM ref.part OFFSET 1 LIMIT 1), @q2, @p2);",
                new { poid, q1, q2, p1, p2 }));

            // читаем сумму из вью
            var total = await Db.WithApp(c => c.ExecuteScalarAsync<decimal>(
                @"SELECT COALESCE(""TotalAmount"",0) FROM doc.""PurchaseOrder"" WHERE ""POID""=@poid",
                new { poid }));

            var expected = q1 * p1 + q2 * p2;
            Assert.That(total, Is.EqualTo(expected).Within(0.01m),
                "TotalAmount в заказе должен равняться сумме по строкам (QtyOrdered*UnitPrice).");
        }

        [Test]
        public async Task WorkOrder_Insert_Generates_WONumber_And_Respects_Sequence_Grants()
        {
            var cust = await Db.WithAdmin(c => c.ExecuteScalarAsync<Guid>(
                @"SELECT customerid FROM ref.customer LIMIT 1"));
            var veh = await Db.WithAdmin(c => c.ExecuteScalarAsync<Guid>(
                @"SELECT vehicleid FROM ref.vehicle LIMIT 1"));

            var row = await Db.WithApp(c => c.QuerySingleAsync(
                @"INSERT INTO doc.""WorkOrder""
                  (""CustomerID"",""VehicleID"",""WODate"",""Status"",""MileageAtIn"",""WarrantyFlag"",""Notes"")
                  VALUES (@cust,@veh,current_date,'Draft',1000,false,'autotest')
                  RETURNING ""WONumber"",""WOID""", new { cust, veh }));

            string won = row.WONumber;
            Assert.That(won, Does.StartWith("WO-"));
        }

        [Test]
        public async Task Conduct_WorkOrder_Fails_When_Status_Done()
        {
            var woid = await Db.WithApp(c => c.ExecuteScalarAsync<Guid>(
                @"INSERT INTO doc.""WorkOrder""
                  (""CustomerID"",""VehicleID"",""WODate"",""Status"",""MileageAtIn"",""WarrantyFlag"",""Notes"")
                  VALUES ((SELECT customerid FROM ref.customer LIMIT 1),
                          (SELECT vehicleid FROM ref.vehicle LIMIT 1),
                          current_date,'Done',5000,false,'autotest-done')
                  RETURNING ""WOID"""));

            var ex = Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await Db.WithApp(c => c.ExecuteAsync(@"SELECT doc.svc_conduct_workorder(@woid)", new { woid }));
            });
            Assert.That(ex!.Message, Does.Contain("must be Draft/InProgress"));
        }

        [Test]
        public async Task StockBalance_Select_Works_And_Update_Is_Rollbacked()
        {
            // SELECT — должен работать
            var cnt = await Db.WithApp(c =>
                c.ExecuteScalarAsync<int>(@"SELECT COUNT(*) FROM inv.""StockBalance"""));
            Assert.That(cnt, Is.GreaterThanOrEqualTo(0));

            // Попробуем апдейт в транзакции и откатим (под любую конфигурацию прав)
            await Db.WithApp(async c =>
            {
                using var tx = c.BeginTransaction();
                var affected = await c.ExecuteAsync(
                    @"UPDATE inv.""StockBalance"" SET ""RecalcDate""=NOW()");
                Assert.That(affected, Is.GreaterThanOrEqualTo(0)); // просто фиксируем, что команда исполнима
                tx.Rollback();
            });
        }

        [Test]
        public async Task POItem_LineNo_Persisted_And_Orders()
        {
            var poid = await CreatePoWithTwoItemsAsync();

            var lineNos = (await Db.WithApp(c => c.QueryAsync<int>(
                @"SELECT ""LineNo"" 
                  FROM doc.""POItem"" 
                  WHERE ""POID""=@poid 
                  ORDER BY ""LineNo""", new { poid }))).ToArray();

            Assert.That(lineNos, Is.EqualTo(new[] { 1, 2 }));
        }

        [Test]
        public void CustomerPayment_Uses_PayDate_Column()
        {
            var ex = Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await Db.WithApp(c => c.ExecuteAsync(
                    @"SELECT p.""PaymentDate"" FROM doc.""CustomerPayment"" p LIMIT 1"));
            });
            Assert.That(ex, Is.Not.Null, "Запрос к PaymentDate должен падать — колонки нет");

            Assert.DoesNotThrowAsync(async () =>
            {
                await Db.WithApp(c => c.ExecuteAsync(
                    @"SELECT p.""PayDate"" FROM doc.""CustomerPayment"" p LIMIT 1"));
            });
        }
    }
}
