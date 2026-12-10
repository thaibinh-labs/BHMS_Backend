using Npgsql;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Data;

/// <summary>
/// Sizes of the repeatable report dataset. The defaults give 30 Properties, 1,500 Rooms, 30,000
/// Contracts and Occupancies, 60,000 Invoices, 120,000 Payments and 150,000 allocations.
/// </summary>
internal sealed record ReportBenchmarkScale(
    int Properties = 30,
    int RoomsPerProperty = 50,
    int ContractsPerRoom = 20,
    int Tenants = 10_000
)
{
    public int Rooms => Properties * RoomsPerProperty;

    public int Contracts => Rooms * ContractsPerRoom;
}

/// <summary>
/// Fills a migrated database with a deterministic dataset through set-based SQL. Every Room has a
/// history of ended Contracts and, for four Rooms in five, one active Contract. Each Contract has
/// a primary holder, two Invoices (issued, cancelled or draft), four Payments and their allocations, a held Deposit for active and some ended Contracts and a few refunds; an invoice may
/// be unpaid, partly paid or fully paid, and due dates run up to today. Every Tenant has a phone,
/// a document number and an active link to each Property of their Contracts.
/// </summary>
internal static class ReportBenchmarkSeed
{
    private const string Statements = """
        CREATE TEMP TABLE seed_contract ON COMMIT DROP AS
        SELECT n,
            (n - 1) / @cpr + 1 AS room_no,
            (n - 1) % @cpr + 1 AS k,
            ((n - 1) / @cpr) / @rpp + 1 AS property_no,
            ((n - 1) / @cpr) % @rpp AS room_in_property,
            ((n - 1) % @cpr = @cpr - 1 AND ((n - 1) / @cpr + 1) % 5 <> 0) AS is_active,
            current_date - (@cpr * 40 + 60) + ((n - 1) % @cpr + 1) * 40 AS start_date
        FROM generate_series(1, @properties * @rpp * @cpr) n;

        INSERT INTO "Properties" ("Id", "Code", "NormalizedCode", "Name", "Status", "Created", "LastModified")
        SELECT md5('bench:property:' || i)::uuid, 'BP' || i, 'BP' || i, 'Benchmark property ' || i, 'active', now(), now()
        FROM generate_series(1, @properties) i;

        INSERT INTO "Rooms" ("Id", "PropertyId", "Code", "NormalizedCode", "TypeLabel", "Capacity", "CurrentRentalAmount", "Status", "Created", "LastModified")
        SELECT md5('bench:room:' || r)::uuid, md5('bench:property:' || ((r - 1) / @rpp + 1))::uuid,
            'R' || ((r - 1) % @rpp + 1), 'R' || ((r - 1) % @rpp + 1), 'Studio', 2, 3000000,
            CASE WHEN r % 5 = 0 THEN 'available' ELSE 'occupied' END, now(), now()
        FROM generate_series(1, @properties * @rpp) r;

        INSERT INTO "Tenants" ("Id", "FullName", "NormalizedFullName", "Phone", "NormalizedPhone",
            "IdentityDocumentType", "IdentityDocumentNumber", "IdentityDocumentNormalizedNumber", "Status", "Created", "LastModified")
        SELECT md5('bench:tenant:' || t)::uuid, 'Benchmark tenant ' || t, 'BENCHMARK TENANT ' || t,
            '09' || lpad(t::text, 8, '0'), '09' || lpad(t::text, 8, '0'),
            'CCCD', '0790' || lpad(t::text, 8, '0'), '0790' || lpad(t::text, 8, '0'), 'active', now(), now()
        FROM generate_series(1, @tenants) t;

        INSERT INTO "Contracts" ("Id", "Code", "CodeSequence", "PropertyId", "RoomId", "StartDate", "PlannedEndDate", "Status",
            "RentAmount", "AgreedDepositAmount", "BillingDay", "ChargeStartBasis",
            "SignedOn", "SignedBy", "SignedAt", "ActualEndDate", "ClosureReason", "ClosedAt", "ClosedBy", "Created", "LastModified")
        SELECT md5('bench:contract:' || n)::uuid, 'BC-' || n, room_in_property * @cpr + k,
            md5('bench:property:' || property_no)::uuid, md5('bench:room:' || room_no)::uuid, start_date,
            CASE WHEN is_active THEN current_date + (room_no % 90) END,
            CASE WHEN is_active THEN 'active' ELSE 'ended' END,
            3000000, 3000000, 5, 'contract_start', start_date, md5('bench:user')::uuid, start_date,
            CASE WHEN is_active THEN NULL ELSE start_date + 39 END,
            CASE WHEN is_active THEN NULL ELSE 'Benchmark closure' END,
            CASE WHEN is_active THEN NULL ELSE now() END,
            CASE WHEN is_active THEN NULL ELSE md5('bench:user')::uuid END, now(), now()
        FROM seed_contract;

        INSERT INTO "Occupancies" ("Id", "ContractId", "TenantId", "StartDate", "EndDate", "Status")
        SELECT md5('bench:occupancy:' || n)::uuid, md5('bench:contract:' || n)::uuid, md5('bench:tenant:' || ((n - 1) % @tenants + 1))::uuid,
            start_date, CASE WHEN is_active THEN NULL ELSE start_date + 39 END,
            CASE WHEN is_active THEN 'active' ELSE 'ended' END
        FROM seed_contract;

        INSERT INTO "TenantPropertyLinks" ("Id", "TenantId", "PropertyId", "StartedAt", "EndedAt")
        SELECT md5('bench:link:' || tenant_no || ':' || property_no)::uuid, md5('bench:tenant:' || tenant_no)::uuid,
            md5('bench:property:' || property_no)::uuid, now(), NULL
        FROM (SELECT DISTINCT (n - 1) % @tenants + 1 AS tenant_no, property_no FROM seed_contract) links;

        INSERT INTO "ContractMembers" ("Id", "ContractId", "TenantId", "Role")
        SELECT md5('bench:member:' || n)::uuid, md5('bench:contract:' || n)::uuid,
            md5('bench:tenant:' || ((n - 1) % @tenants + 1))::uuid, 'primary_contract_holder'
        FROM seed_contract;

        INSERT INTO "Invoices" ("Id", "PropertyId", "ContractId", "ContractCode", "RoomId", "RoomCode",
            "RecipientTenantId", "RecipientName", "Month", "DueDate", "Status", "Code", "CodeSequence", "IssueDate",
            "IssuedAt", "OriginalTotal", "AdjustmentTotal", "AdjustmentCount", "IsSettlement",
            "CancelReason", "CancelledAt", "CancelledBy", "Created", "LastModified")
        SELECT md5('bench:invoice:' || c.n || ':' || m)::uuid, md5('bench:property:' || c.property_no)::uuid,
            md5('bench:contract:' || c.n)::uuid, 'BC-' || c.n, md5('bench:room:' || c.room_no)::uuid, 'R' || (c.room_in_property + 1),
            md5('bench:tenant:' || ((c.n - 1) % @tenants + 1))::uuid, 'Benchmark tenant ' || ((c.n - 1) % @tenants + 1),
            (date_trunc('month', c.start_date) + m * interval '1 month')::date, c.start_date + m * 30,
            s.status,
            CASE WHEN s.status = 'issued' THEN 'INV-' || c.n || '-' || m END,
            CASE WHEN s.status = 'issued' THEN c.room_in_property * @cpr * 2 + (c.k - 1) * 2 + m END,
            CASE WHEN s.status = 'issued' THEN c.start_date + m * 30 - 10 END,
            CASE WHEN s.status = 'issued' THEN now() END,
            CASE WHEN s.status = 'issued' THEN s.total END, 0, 0, false,
            CASE WHEN s.status = 'cancelled' THEN 'Benchmark cancellation' END,
            CASE WHEN s.status = 'cancelled' THEN now() END,
            CASE WHEN s.status = 'cancelled' THEN md5('bench:user')::uuid END, now(), now()
        FROM seed_contract c
        CROSS JOIN generate_series(1, 2) m
        CROSS JOIN LATERAL (
            SELECT CASE (c.n + m) % 20 WHEN 0 THEN 'cancelled' WHEN 1 THEN 'draft' ELSE 'issued' END AS status,
                CASE WHEN c.n % 4 = 0 THEN 600000 ELSE 1000000 + (c.n % 7) * 100000 END AS total
        ) s;

        INSERT INTO "Payments" ("Id", "PropertyId", "ContractId", "Code", "CodeSequence", "Amount", "Method", "PaymentDate",
            "VoidReason", "VoidedAt", "VoidedBy", "Created", "LastModified")
        SELECT md5('bench:payment:' || c.n || ':' || p)::uuid, md5('bench:property:' || c.property_no)::uuid,
            md5('bench:contract:' || c.n)::uuid, 'PAY-' || c.n || '-' || p, c.room_in_property * @cpr * 4 + (c.k - 1) * 4 + p,
            CASE WHEN p = 4 THEN 400000 ELSE 200000 END, CASE WHEN (c.n + p) % 2 = 0 THEN 'cash' ELSE 'bank_transfer' END,
            c.start_date + p * 20,
            CASE WHEN (c.n + p) % 50 = 0 THEN 'Benchmark void' END,
            CASE WHEN (c.n + p) % 50 = 0 THEN now() END,
            CASE WHEN (c.n + p) % 50 = 0 THEN md5('bench:user')::uuid END, now(), now()
        FROM seed_contract c
        CROSS JOIN generate_series(1, 4) p;

        INSERT INTO "PaymentAllocations" ("Id", "PaymentId", "InvoiceId", "Amount", "CreatedAt")
        SELECT md5('bench:allocation:' || c.n || ':' || p || ':' || j)::uuid, md5('bench:payment:' || c.n || ':' || p)::uuid,
            md5('bench:invoice:' || c.n || ':' || CASE WHEN p IN (1, 2) OR (p = 4 AND j = 1) THEN 1 ELSE 2 END)::uuid,
            200000, now()
        FROM seed_contract c
        CROSS JOIN generate_series(1, 4) p
        CROSS JOIN generate_series(1, 2) j
        WHERE j = 1 OR p = 4;

        INSERT INTO "ContractDeposits" ("Id", "ContractId", "Amount", "CollectedOn", "Method", "Reference", "Status",
            "Created", "LastModified")
        SELECT md5('bench:deposit:' || n)::uuid, md5('bench:contract:' || n)::uuid, 3000000, start_date, 'cash', NULL,
            'held', now(), now()
        FROM seed_contract
        WHERE is_active OR n % 20 = 0;

        INSERT INTO "PaymentRefunds" ("Id", "PaymentId", "Amount", "RefundDate", "Method", "Reason", "CreatedAt")
        SELECT md5('bench:refund:' || n)::uuid, md5('bench:payment:' || n || ':1')::uuid, 50000, start_date + 21, 'cash',
            'Benchmark refund', now()
        FROM seed_contract
        WHERE n % 25 = 0 AND (n + 1) % 50 <> 0;

        ANALYZE;
        """;

    public static async Task SeedAsync(
        string connectionString,
        ReportBenchmarkScale scale,
        CancellationToken cancellationToken = default
    )
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (
            var command = new NpgsqlCommand(Statements, connection, transaction)
            {
                CommandTimeout = 600,
            }
        )
        {
            command.Parameters.AddWithValue("properties", scale.Properties);
            command.Parameters.AddWithValue("rpp", scale.RoomsPerProperty);
            command.Parameters.AddWithValue("cpr", scale.ContractsPerRoom);
            command.Parameters.AddWithValue("tenants", scale.Tenants);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
    }
}
