using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dapper;

namespace AutoService.Data
{
    public interface IRefRepository
    {
        // --- TaxRate ---
        Task<IReadOnlyList<TaxRateDto>> GetTaxRatesAsync(CancellationToken ct = default);
        Task<TaxRateDto> UpsertTaxRateAsync(TaxRateUpsert dto, CancellationToken ct = default);

        // --- PaymentMethod ---
        Task<IReadOnlyList<PaymentMethodDto>> GetPaymentMethodsAsync(CancellationToken ct = default);

        // --- Warehouse ---
        Task<IReadOnlyList<WarehouseDto>> GetWarehousesAsync(CancellationToken ct = default);
        Task<WarehouseDto> UpsertWarehouseAsync(WarehouseUpsert dto, CancellationToken ct = default);

        // --- Part ---
        Task<IReadOnlyList<PartDto>> GetPartsAsync(string? search = null, CancellationToken ct = default);
        Task<PartDto> UpsertPartAsync(PartUpsert dto, CancellationToken ct = default);

        // --- Supplier ---
        Task<IReadOnlyList<SupplierDto>> GetSuppliersAsync(string? search = null, CancellationToken ct = default);
        Task<SupplierDto> UpsertSupplierAsync(SupplierUpsert dto, CancellationToken ct = default);

        // --- ServiceOperation ---
        Task<IReadOnlyList<ServiceOperationDto>> GetServiceOperationsAsync(string? search = null, CancellationToken ct = default);
        Task<ServiceOperationDto> UpsertServiceOperationAsync(ServiceOperationUpsert dto, CancellationToken ct = default);

        // --- Customer & Vehicle ---
        Task<IReadOnlyList<CustomerDto>> GetCustomersAsync(string? search = null, CancellationToken ct = default);
        Task<CustomerDto> UpsertCustomerAsync(CustomerUpsert dto, CancellationToken ct = default);
        Task<VehicleDto> UpsertVehicleAsync(VehicleUpsert dto, CancellationToken ct = default);

        // --- Utils ---
        Task<decimal> GetPriceForServiceAsync(Guid serviceId, DateTime onDate, CancellationToken ct = default);
        Task<decimal> GetPriceForPartAsync(Guid partId, DateTime onDate, CancellationToken ct = default);
    }

    public sealed class RefRepository : IRefRepository
    {
        private readonly ISqlRunner _sql;

        public RefRepository(ISqlRunner sql) => _sql = sql;

        // ---------------- TaxRate ----------------

        public async Task<IReadOnlyList<TaxRateDto>> GetTaxRatesAsync(CancellationToken ct = default)
        {
            const string sql = @"
SELECT ""TaxRateID"" as TaxRateId, ""Code"", ""Name"", ""RatePct"" as Rate,
       ""ValidFrom"", ""ValidTo"", ""IsActive""
FROM ref.""TaxRate""
ORDER BY ""Code"", ""ValidFrom"" DESC;";
            var rows = await _sql.QueryAsync<TaxRateDto>(sql, ct: ct);
            return rows.AsList();
        }

        public async Task<TaxRateDto> UpsertTaxRateAsync(TaxRateUpsert dto, CancellationToken ct = default)
        {
            const string sql = @"
INSERT INTO ref.""TaxRate"" (""TaxRateID"", ""Code"", ""Name"", ""RatePct"", ""ValidFrom"", ""ValidTo"", ""IsActive"")
VALUES (COALESCE(@TaxRateId, gen_random_uuid()), @Code, @Name, @Rate, @ValidFrom, @ValidTo, COALESCE(@IsActive,true))
ON CONFLICT (""Code"", ""ValidFrom"") DO UPDATE
SET ""Name""=EXCLUDED.""Name"", ""RatePct""=EXCLUDED.""RatePct"", ""ValidTo""=EXCLUDED.""ValidTo"", ""IsActive""=EXCLUDED.""IsActive""
RETURNING ""TaxRateID"" as TaxRateId, ""Code"", ""Name"", ""RatePct"" as Rate, ""ValidFrom"", ""ValidTo"", ""IsActive"";";

            var row = await _sql.QuerySingleAsync<TaxRateDto>(sql, new
            {
                dto.TaxRateId,
                dto.Code,
                dto.Name,
                dto.Rate,
                dto.ValidFrom,
                dto.ValidTo,
                dto.IsActive
            }, ct: ct);
            return row;
        }

        // ---------------- PaymentMethod ----------------

        public async Task<IReadOnlyList<PaymentMethodDto>> GetPaymentMethodsAsync(CancellationToken ct = default)
        {
            const string sql = @"
SELECT ""PaymentMethodID"" as PaymentMethodId, ""Code"", ""Name"", ""IsCash"", ""IsActive""
FROM ref.""PaymentMethod""
ORDER BY ""Code"";";
            var rows = await _sql.QueryAsync<PaymentMethodDto>(sql, ct: ct);
            return rows.AsList();
        }

        // ---------------- Warehouse ----------------

        public async Task<IReadOnlyList<WarehouseDto>> GetWarehousesAsync(CancellationToken ct = default)
        {
            const string sql = @"
SELECT ""WarehouseID"" as WarehouseId, ""Code"", ""Name"", ""Address"", ""IsActive""
FROM ref.""Warehouse""
ORDER BY ""Code"";";
            var rows = await _sql.QueryAsync<WarehouseDto>(sql, ct: ct);
            return rows.AsList();
        }

        public async Task<WarehouseDto> UpsertWarehouseAsync(WarehouseUpsert dto, CancellationToken ct = default)
        {
            const string sql = @"
INSERT INTO ref.""Warehouse"" (""WarehouseID"", ""Code"", ""Name"", ""Address"", ""IsActive"")
VALUES (COALESCE(@WarehouseId, gen_random_uuid()), @Code, @Name, @Address, COALESCE(@IsActive,true))
ON CONFLICT (""Code"") DO UPDATE
SET ""Name""=EXCLUDED.""Name"", ""Address""=EXCLUDED.""Address"", ""IsActive""=EXCLUDED.""IsActive""
RETURNING ""WarehouseID"" as WarehouseId, ""Code"", ""Name"", ""Address"", ""IsActive"";";
            return await _sql.QuerySingleAsync<WarehouseDto>(sql, dto, ct: ct);
        }

        // ---------------- Part ----------------

        public async Task<IReadOnlyList<PartDto>> GetPartsAsync(string? search = null, CancellationToken ct = default)
        {
            var sql = @"
SELECT p.""PartID"" as PartId, p.""SKU"", p.""Name"", p.""Unit"", p.""TaxRateID"" as TaxRateId,
       p.""MinStock"", p.""IsActive"",
       (SELECT ""Code"" FROM ref.""TaxRate"" t WHERE t.""TaxRateID"" = p.""TaxRateID"") as TaxCode
FROM ref.""Part"" p
WHERE (@q IS NULL OR p.""SKU"" ILIKE '%'||@q||'%' OR p.""Name"" ILIKE '%'||@q||'%')
ORDER BY p.""SKU"";";
            var rows = await _sql.QueryAsync<PartDto>(sql, new { q = string.IsNullOrWhiteSpace(search) ? null : search }, ct: ct);
            return rows.AsList();
        }

        public async Task<PartDto> UpsertPartAsync(PartUpsert dto, CancellationToken ct = default)
        {
            const string sql = @"
WITH pick_tax AS (
  SELECT COALESCE(@TaxRateId, (SELECT ""TaxRateID"" FROM ref.""TaxRate"" WHERE ""Code""=@TaxCode ORDER BY ""ValidFrom"" DESC LIMIT 1)) as tax_id
)
INSERT INTO ref.""Part"" (""PartID"", ""SKU"", ""Name"", ""Unit"", ""TaxRateID"", ""MinStock"", ""IsActive"")
SELECT COALESCE(@PartId, gen_random_uuid()), @SKU, @Name, @Unit, tax_id, COALESCE(@MinStock,0), COALESCE(@IsActive,true)
FROM pick_tax
ON CONFLICT (""SKU"") DO UPDATE
SET ""Name""=EXCLUDED.""Name"",
    ""Unit""=EXCLUDED.""Unit"",
    ""TaxRateID""=EXCLUDED.""TaxRateID"",
    ""MinStock""=EXCLUDED.""MinStock"",
    ""IsActive""=EXCLUDED.""IsActive""
RETURNING ""PartID"" as PartId, ""SKU"", ""Name"", ""Unit"", ""TaxRateID"" as TaxRateId, ""MinStock"", ""IsActive"",
          (SELECT ""Code"" FROM ref.""TaxRate"" t WHERE t.""TaxRateID"" = ref.""Part"".""TaxRateID"") as TaxCode;";
            return await _sql.QuerySingleAsync<PartDto>(sql, dto, ct: ct);
        }

        // ---------------- Supplier ----------------

        public async Task<IReadOnlyList<SupplierDto>> GetSuppliersAsync(string? search = null, CancellationToken ct = default)
        {
            const string sql = @"
SELECT ""SupplierID"" as SupplierId, ""Name"", ""INN_KPP"" as InnKpp, ""Phone"", ""Email"", ""Address"",
       ""PaymentTerms"", ""IsActive""
FROM ref.""Supplier""
WHERE (@q IS NULL OR ""Name"" ILIKE '%'||@q||'%' OR ""INN_KPP"" ILIKE '%'||@q||'%')
ORDER BY ""Name"";";
            var rows = await _sql.QueryAsync<SupplierDto>(sql, new { q = string.IsNullOrWhiteSpace(search) ? null : search }, ct: ct);
            return rows.AsList();
        }

        public async Task<SupplierDto> UpsertSupplierAsync(SupplierUpsert dto, CancellationToken ct = default)
        {
            const string sql = @"
INSERT INTO ref.""Supplier"" (""SupplierID"", ""Name"", ""INN_KPP"", ""Phone"", ""Email"", ""Address"", ""PaymentTerms"", ""IsActive"")
VALUES (COALESCE(@SupplierId, gen_random_uuid()), @Name, @InnKpp, @Phone, @Email, @Address, @PaymentTerms, COALESCE(@IsActive,true))
ON CONFLICT (""Name"") DO UPDATE
SET ""INN_KPP""=EXCLUDED.""INN_KPP"", ""Phone""=EXCLUDED.""Phone"", ""Email""=EXCLUDED.""Email"",
    ""Address""=EXCLUDED.""Address"", ""PaymentTerms""=EXCLUDED.""PaymentTerms"", ""IsActive""=EXCLUDED.""IsActive""
RETURNING ""SupplierID"" as SupplierId, ""Name"", ""INN_KPP"" as InnKpp, ""Phone"", ""Email"", ""Address"", ""PaymentTerms"", ""IsActive"";";
            return await _sql.QuerySingleAsync<SupplierDto>(sql, dto, ct: ct);
        }

        // ---------------- ServiceOperation ----------------

        public async Task<IReadOnlyList<ServiceOperationDto>> GetServiceOperationsAsync(string? search = null, CancellationToken ct = default)
        {
            const string sql = @"
SELECT s.""ServiceID""         as ServiceId,
       s.""Code"",
       s.""Name"",
       s.""StandardHours"",
       s.""BasePrice"",
       s.""DefaultTaxRateID""  as TaxRateId,
       TRUE                    as ""IsActive"",     -- синтетическое поле (в таблице его нет)
       NULL::text              as ""TaxCode""       -- больше не лезем в TaxRate
FROM ref.""ServiceOperation"" s
WHERE (@q IS NULL OR s.""Code"" ILIKE '%'||@q||'%' OR s.""Name"" ILIKE '%'||@q||'%')
ORDER BY s.""Code"";";
            var rows = await _sql.QueryAsync<ServiceOperationDto>(
                sql, new { q = string.IsNullOrWhiteSpace(search) ? null : search }, ct: ct);
            return rows.AsList();
        }


        public async Task<ServiceOperationDto> UpsertServiceOperationAsync(ServiceOperationUpsert dto, CancellationToken ct = default)
        {
            const string sql = @"
WITH pick_tax AS (
  SELECT COALESCE(@TaxRateId,
         (SELECT ""TaxRateID""
            FROM ref.""TaxRate""
           WHERE ""Code"" = @TaxCode
        ORDER BY ""ValidFrom"" DESC
           LIMIT 1)) as tax_id
)
INSERT INTO ref.""ServiceOperation""
       (""ServiceID"", ""Code"", ""Name"", ""StandardHours"", ""BasePrice"", ""DefaultTaxRateID"")
SELECT COALESCE(@ServiceId, gen_random_uuid()),
       @Code, @Name, @StandardHours, @BasePrice, tax_id
FROM pick_tax
ON CONFLICT (""Code"") DO UPDATE
   SET ""Name""            = EXCLUDED.""Name"",
       ""StandardHours""   = EXCLUDED.""StandardHours"",
       ""BasePrice""       = EXCLUDED.""BasePrice"",
       ""DefaultTaxRateID""= EXCLUDED.""DefaultTaxRateID""
RETURNING ""ServiceID""        as ServiceId,
          ""Code"",
          ""Name"",
          ""StandardHours"",
          ""BasePrice"",
          ""DefaultTaxRateID"" as TaxRateId,
          TRUE                 as ""IsActive"",
          NULL::text           as ""TaxCode"";";   // не трогаем TaxRate при возврате
            return await _sql.QuerySingleAsync<ServiceOperationDto>(sql, dto, ct: ct);
        }

        // ---------------- Customer & Vehicle ----------------

        public async Task<IReadOnlyList<CustomerDto>> GetCustomersAsync(string? search = null, CancellationToken ct = default)
        {
            const string sql = @"
SELECT ""CustomerID"" as CustomerId, ""Name"", ""Type"", ""Phone"", ""Email"", ""INN"", ""KPP"", ""Address"", ""Notes""
FROM ref.""Customer""
WHERE (@q IS NULL OR ""Name"" ILIKE '%'||@q||'%' OR ""Phone"" ILIKE '%'||@q||'%' OR ""Email"" ILIKE '%'||@q||'%')
ORDER BY ""Name"";";
            var rows = await _sql.QueryAsync<CustomerDto>(sql, new { q = string.IsNullOrWhiteSpace(search) ? null : search }, ct: ct);
            return rows.AsList();
        }

        public async Task<CustomerDto> UpsertCustomerAsync(CustomerUpsert dto, CancellationToken ct = default)
        {
            const string sql = @"
INSERT INTO ref.""Customer"" (""CustomerID"", ""Name"", ""Type"", ""Phone"", ""Email"", ""INN"", ""KPP"", ""Address"", ""Notes"")
VALUES (COALESCE(@CustomerId, gen_random_uuid()), @Name, @Type, @Phone, @Email, @INN, @KPP, @Address, @Notes)
ON CONFLICT (""INN"") WHERE ""Type""='Company' DO UPDATE
SET ""Name""=EXCLUDED.""Name"", ""Phone""=EXCLUDED.""Phone"", ""Email""=EXCLUDED.""Email"",
    ""KPP""=EXCLUDED.""KPP"", ""Address""=EXCLUDED.""Address"", ""Notes""=EXCLUDED.""Notes""
RETURNING ""CustomerID"" as CustomerId, ""Name"", ""Type"", ""Phone"", ""Email"", ""INN"", ""KPP"", ""Address"", ""Notes"";";
            return await _sql.QuerySingleAsync<CustomerDto>(sql, dto, ct: ct);
        }

        public async Task<VehicleDto> UpsertVehicleAsync(VehicleUpsert dto, CancellationToken ct = default)
        {
            const string sql = @"
INSERT INTO ref.""Vehicle"" (""VehicleID"", ""CustomerID"", ""VIN"", ""PlateNumber"", ""Make"", ""Model"", ""Year"", ""Engine"", ""Color"", ""Mileage"", ""Notes"")
VALUES (COALESCE(@VehicleId, gen_random_uuid()), @CustomerId, @VIN, @PlateNumber, @Make, @Model, @Year, @Engine, @Color, @Mileage, @Notes)
ON CONFLICT (""VIN"") DO UPDATE
SET ""CustomerID""=EXCLUDED.""CustomerID"", ""PlateNumber""=EXCLUDED.""PlateNumber"",
    ""Make""=EXCLUDED.""Make"", ""Model""=EXCLUDED.""Model"", ""Year""=EXCLUDED.""Year"",
    ""Engine""=EXCLUDED.""Engine"", ""Color""=EXCLUDED.""Color"", ""Mileage""=GREATEST(ref.""Vehicle"".""Mileage"", EXCLUDED.""Mileage""),
    ""Notes""=EXCLUDED.""Notes""
RETURNING ""VehicleID"" as VehicleId, ""CustomerID"" as CustomerId, ""VIN"", ""PlateNumber"", ""Make"", ""Model"", ""Year"", ""Engine"", ""Color"", ""Mileage"", ""Notes"";";
            return await _sql.QuerySingleAsync<VehicleDto>(sql, dto, ct: ct);
        }

        // ---------------- Utils ----------------

        public Task<decimal> GetPriceForServiceAsync(Guid serviceId, DateTime onDate, CancellationToken ct = default)
            => _sql.QuerySingleAsync<decimal>("ref.price_get", new { p_item = serviceId, p_type = "Service", p_on = onDate.Date }, commandType: System.Data.CommandType.StoredProcedure, ct: ct);

        public Task<decimal> GetPriceForPartAsync(Guid partId, DateTime onDate, CancellationToken ct = default)
            => _sql.QuerySingleAsync<decimal>("ref.price_get", new { p_item = partId, p_type = "Part", p_on = onDate.Date }, commandType: System.Data.CommandType.StoredProcedure, ct: ct);
    }

    // ======================= Local DTOs (минимум) =======================

    public sealed record TaxRateDto(Guid TaxRateId, string Code, string Name, decimal Rate, DateTime ValidFrom, DateTime? ValidTo, bool IsActive);
    public sealed record TaxRateUpsert(Guid? TaxRateId, string Code, string Name, decimal Rate, DateTime ValidFrom, DateTime? ValidTo, bool? IsActive);

    public sealed record PaymentMethodDto(Guid PaymentMethodId, string Code, string Name, bool IsCash, bool IsActive);

    public sealed record WarehouseDto(Guid WarehouseId, string Code, string Name, string? Address, bool IsActive);
    public sealed record WarehouseUpsert(Guid? WarehouseId, string Code, string Name, string? Address, bool? IsActive);

    public sealed record PartDto(Guid PartId, string SKU, string Name, string Unit, Guid TaxRateId, decimal MinStock, bool IsActive, string? TaxCode);
    public sealed record PartUpsert(Guid? PartId, string SKU, string Name, string Unit, Guid? TaxRateId, string? TaxCode, decimal? MinStock, bool? IsActive);

    public sealed record SupplierDto(Guid SupplierId, string Name, string? InnKpp, string? Phone, string? Email, string? Address, string? PaymentTerms, bool IsActive);
    public sealed record SupplierUpsert(Guid? SupplierId, string Name, string? InnKpp, string? Phone, string? Email, string? Address, string? PaymentTerms, bool? IsActive);

    public sealed record ServiceOperationDto(Guid ServiceId, string Code, string Name, decimal StandardHours, decimal BasePrice, Guid TaxRateId, bool IsActive, string? TaxCode);
    public sealed record ServiceOperationUpsert(Guid? ServiceId, string Code, string Name, decimal StandardHours, decimal BasePrice, Guid? TaxRateId, string? TaxCode, bool? IsActive);

    public sealed record CustomerDto(Guid CustomerId, string Name, string Type, string? Phone, string? Email, string? INN, string? KPP, string? Address, string? Notes);
    public sealed record CustomerUpsert(Guid? CustomerId, string Name, string Type, string? Phone, string? Email, string? INN, string? KPP, string? Address, string? Notes);

    // POCO с пустым конструктором для корректной материализации Dapper
    public sealed class VehicleDto
    {
        public VehicleDto() { }

        public Guid VehicleId { get; set; }
        public Guid CustomerId { get; set; }
        public string VIN { get; set; } = "";
        public string? PlateNumber { get; set; }
        public string? Make { get; set; }
        public string? Model { get; set; }
        public int? Year { get; set; }
        public string? Engine { get; set; }
        public string? Color { get; set; }
        public int? Mileage { get; set; }
        public string? Notes { get; set; }
    }

    public sealed record VehicleUpsert(Guid? VehicleId, Guid CustomerId, string VIN, string? PlateNumber, string? Make, string? Model, int? Year, string? Engine, string? Color, int? Mileage, string? Notes);
}
