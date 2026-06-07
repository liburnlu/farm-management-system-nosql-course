namespace FarmManagementSystem;

using System;
using System.Threading.Tasks;
using Npgsql;
using Neo4j.Driver;

public static class DataValidation
{
    public static async Task RunDataValidationAsync(NpgsqlDataSource pgDataSource, IAsyncSession neoSession)
    {
        int passed = 0;
        int failed = 0;

        // Helper function to handle pass/fail reporting
        void Report(string checkName, bool success, string detail = "")
        {
            if (success)
            {
                Console.WriteLine($"  [PASS] {checkName}");
                passed++;
            }
            else
            {
                Console.WriteLine($"  [FAIL] {checkName} — {detail}");
                failed++;
            }
        }

        // Helper function to evaluate straightforward 1-to-1 node record counts
        async Task CheckCounts(string label, string pgSql, string neoSql)
        {
            try
            {
                using var cmd = pgDataSource.CreateCommand(pgSql);
                long pgCount = Convert.ToInt64(await cmd.ExecuteScalarAsync());

                var neoResult = await neoSession.RunAsync(neoSql);
                var neoRecord = await neoResult.SingleAsync();
                long neoCount = neoRecord[0].As<long>();

                Report($"{label} count (PG={pgCount}, Neo={neoCount})", pgCount == neoCount,
                    $"Expected {pgCount}, found {neoCount} in Neo4j");
            }
            catch (Exception ex)
            {
                Report(label, false, $"Exception encountered during query execution: {ex.Message}");
            }
        }

        // =======================================================
        // 1. RECORD COUNT CHECKS (NODES & ENTITIES)
        // =======================================================
        Console.WriteLine("--- Record Count Checks ---");

        await CheckCounts("Farm_Sections", "SELECT COUNT(*) FROM Farm_Sections",
            "MATCH (s:Farm_Section) RETURN COUNT(s)");
        await CheckCounts("Crops", "SELECT COUNT(*) FROM Crops", "MATCH (c:Crop) RETURN COUNT(c)");
        await CheckCounts("Fields", "SELECT COUNT(*) FROM Fields", "MATCH (f:Field) RETURN COUNT(f)");
        await CheckCounts("Employees", "SELECT COUNT(*) FROM Employees", "MATCH (e:Employee) RETURN COUNT(e)");
        await CheckCounts("Animals", "SELECT COUNT(*) FROM Livestock", "MATCH (a:Animal) RETURN COUNT(a)");
        await CheckCounts("CropPlanting Cycles", "SELECT COUNT(*) FROM Crop_Planting_Cycles",
            "MATCH (cp:CropPlanting) RETURN COUNT(cp)");
        await CheckCounts("FeedTypes", "SELECT COUNT(*) FROM Feed_Types", "MATCH (ft:FeedType) RETURN COUNT(ft)");
        await CheckCounts("Products", "SELECT COUNT(*) FROM Products", "MATCH (p:Product) RETURN COUNT(p)");
        await CheckCounts("Vaccines (distinct master nodes)",
            "SELECT COUNT(DISTINCT vaccine_name) FROM Vaccination_Schedules",
            "MATCH (v:Vaccine) RETURN COUNT(v)");

        // =======================================================
        // 2. COLLAPSED RELATIONSHIP STRUCTURAL CHECKS
        // =======================================================
        Console.WriteLine("\n--- Aggregated Relationship Counts ---");


        await CheckCounts("Vaccinated Links",
            "SELECT COUNT(*) FROM Vaccination_Schedules",
            "MATCH ()-[r:VACCINATED_WITH]->() RETURN sum(size(r.dates_administered))");


        await CheckCounts("Medical Treatment Links",
            "SELECT COUNT(*) FROM Medical_Records",
            "MATCH ()-[r:TREATED_BY]->() RETURN SUM(size(r.diagnoses))");

        // Check Livestock Production Log 
        await CheckCounts("Aggregated Livestock Production",
            "SELECT COUNT(*) FROM (SELECT animal_id, product_id FROM Livestock_Production_Log GROUP BY animal_id, product_id) AS bundled",
            "MATCH ()-[r:PRODUCED]->() RETURN COUNT(r)");


        // 2. CHECKSUMS / METRIC AGGREGATIONS

        Console.WriteLine("\n--- Checksums & Data-Drift Metrics ---");

        async Task CheckChecksum(string label, string pgSql, string neoSql)
        {
            try
            {
                using var cmd = pgDataSource.CreateCommand(pgSql);
                object pgRes = await cmd.ExecuteScalarAsync();
                double pgSum = pgRes != DBNull.Value ? Convert.ToDouble(pgRes) : 0.0;

                var neoResult = await neoSession.RunAsync(neoSql);
                var neoRecord = await neoResult.SingleAsync();
                double neoSum = neoRecord[0].As<double>();

                // minor delta boundary checks against floating-point variance
                bool success = Math.Abs(pgSum - neoSum) < 0.01;
                Report($"{label} Checksum (PG={pgSum:F2}, Neo={neoSum:F2})", success,
                    $"Data drift detected! Discrepancy of {Math.Abs(pgSum - neoSum):F2}");
            }
            catch (Exception ex)
            {
                Report(label, false, $"Checksum failed due to error: {ex.Message}");
            }
        }

        // Checksum: Total yield across all livestock production events
        await CheckChecksum("Livestock Production Yield Sum",
            "SELECT SUM(quantity_yielded) FROM Livestock_Production_Log",
            "MATCH ()-[r:PRODUCED]->() RETURN SUM(r.total_quantity_yielded)");

        // Checksum: Total Field Size Sum
        await CheckChecksum("Total Field Size In Hectares Sum",
            "SELECT SUM(hectares) FROM Fields",
            "MATCH (f:Field) RETURN SUM(f.hectares)");

        // Checksum: Total Seed/Crop Quantity Yielded Sum
        await CheckChecksum("Total Crop Planting Harvest Volume Sum",
            "SELECT SUM(yield_quantity_tons) FROM Crop_Planting_Cycles",
            "MATCH ()-[r:HARVESTED_AS]->() RETURN SUM(r.yield_quantity_tons)");


        // -------------------------------------------------------
        // 3. EQUIVALENT OPERATION SPOT-CHECKS
        // -------------------------------------------------------
        async Task CheckSpotCheck(string label, string pgSql, string neoSql, int? idValue = null)
        {
            try
            {
                using var cmd = pgDataSource.CreateCommand(pgSql);
                if (idValue.HasValue)
                {
                    cmd.Parameters.AddWithValue("id", idValue.Value);
                }
                else
                {
                    cmd.Parameters.AddWithValue("id", DBNull.Value);
                }

                object pgRes = await cmd.ExecuteScalarAsync();
                double pgVal = pgRes != DBNull.Value ? Convert.ToDouble(pgRes) : 0.0;

                // 2. Execute Neo4j Cypher Query (passing id as null or value)
                var parameters = new { id = idValue };
                var neoResult = await neoSession.RunAsync(neoSql, parameters);
                var neoRecord = await neoResult.SingleAsync();

                // FIX: Neo4j driver maps nulls directly to C# null
                object neoRawValue = neoRecord[0];
                double neoVal = neoRawValue == null ? 0.0 : Convert.ToDouble(neoRawValue);

                // 3. Compare values allowing for minor floating-point deltas
                bool success = Math.Abs(pgVal - neoVal) < 0.01;
                Report(label, success, $"Operational drift! PG: {pgVal:F2}, Neo: {neoVal:F2}");
            }
            catch (Exception ex)
            {
                Report(label, false, $"Spot-check execution error: {ex.Message}");
            }
        }

        Console.WriteLine("\n--- Operational Spot-Check Queries ---");


        // Spot-Check 2: Medical Visit Array Depth for Animal ID 101
        await CheckSpotCheck(
            "Medical Logs for Animal #101",
            "SELECT COUNT(*) FROM Medical_Records WHERE animal_id = @id",
            "MATCH (a:Animal { animal_id: $id })-[r:TREATED_BY]->() RETURN SUM(SIZE(r.diagnoses))",
            101
        );

        // Verifies crop yield mapping matches for a specific field asset
        await CheckSpotCheck(
            "Spot-Check: Harvest Volume for Field #5",
            "SELECT SUM(yield_quantity_tons) FROM Crop_Planting_Cycles WHERE field_id = @id",
            @"MATCH (cp:CropPlanting)-[:PLANTED_IN]->(f:Field { field_id: $id }) 
            MATCH (cp)-[r:HARVESTED_AS]->() 
            RETURN SUM(r.yield_quantity_tons)",
            5
        );
        
        // Compares headcounts of animals inside a specific physical farm section
        await CheckSpotCheck(
            "Spot-Check: Animal Headcount in Section #3",
            "SELECT COUNT(*) FROM Livestock WHERE current_section_id = @id",
            @"MATCH (a:Animal)-[:HOUSED_IN]->(s:Farm_Section { section_id: $id }) 
            RETURN COUNT(a)",
            3
        );
        
        // Cross-checks numeric yield aggregation for a single high-producing animal
        await CheckSpotCheck(
            "Spot-Check: Total Yield from Animal #305",
            "SELECT SUM(quantity_yielded) FROM Livestock_Production_Log WHERE animal_id = @id",
            @"MATCH (a:Animal { animal_id: $id })-[r:PRODUCED]->() 
         RETURN SUM(r.total_quantity_yielded)",
            305
        );

        
        Console.WriteLine("\n=============================================");
        Console.WriteLine($" VALIDATION COMPLETE. PASSED: {passed}, FAILED: {failed}");
        Console.WriteLine("=============================================\n");
    }
}