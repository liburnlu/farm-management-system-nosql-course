namespace FarmManagementSystem;

using Npgsql;
using Neo4j.Driver;

class Program
{
    static async Task Main()
    {
        string pgConnectionString = "Host=localhost;Username=postgres;Password=postgres;Database=FarmManagementSystem";
        using var pgDataSource = NpgsqlDataSource.Create(pgConnectionString);

        using var neoDriver = GraphDatabase.Driver("bolt://localhost:7687", AuthTokens.Basic("neo4j", "neo4jpassword"));
        await using var neoSession = neoDriver.AsyncSession(config => config.WithDatabase("farm-management-system"));

        //Check Postgres
        try
        {
            using var testCmd = pgDataSource.CreateCommand("SELECT 1");
            await testCmd.ExecuteScalarAsync();
            Console.WriteLine("PostgreSQL connection OK.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FATAL] Cannot connect to PostgreSQL: {ex.Message}");
            return;
        }

        // Check Neo4j
        try
        {
            await neoSession.RunAsync("RETURN 1");
            Console.WriteLine("Neo4j connection OK.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FATAL] Cannot connect to Neo4j: {ex.Message}");
            return;
        }


        /*
        //Migration
        try
        {
            await neoSession.RunAsync("MATCH (n) DETACH DELETE n");

            Console.WriteLine("Startin migration...");
            Console.WriteLine("Migrating Sections...");
            using var cmd1 =
                pgDataSource.CreateCommand(
                    "SELECT section_id, section_name, purpose, total_hectares  FROM Farm_Sections");
            using var reader1 = await cmd1.ExecuteReaderAsync();

            while (await reader1.ReadAsync())
            {
                int id = reader1.GetInt32(0);
                string name = reader1.GetString(1);
                string purpose = reader1.GetString(2);
                double hectares = reader1.GetDouble(3);


                await neoSession.RunAsync(
                    "MERGE (s:Farm_Section { section_id: $id }) SET s.name = $name, s.purpose = $purpose,s.hectares = $hectares",
                    new { id = id, name = name, purpose = purpose, hectares = hectares }
                );
            }

            reader1.Close();


            Console.WriteLine("Migrating Crops...");
            using var cmd2 =
                pgDataSource.CreateCommand("SELECT crop_id, crop_name,variety, optimal_ph_level FROM Crops");
            using var reader2 = await cmd2.ExecuteReaderAsync();

            while (await reader2.ReadAsync())
            {
                int id = reader2.GetInt32(0);
                string name = reader2.GetString(1);
                string variety = reader2.GetString(2);
                double ph_level = reader2.GetDouble(3);

                await neoSession.RunAsync(
                    "MERGE (c:Crop { crop_id: $id }) SET c.name = $name, c.variety=$variety,c.ph_level=$ph_level",
                    new { id = id, name = name, variety = variety, ph_level = ph_level }
                );
            }

            reader2.Close();

            Console.WriteLine("Migrating Fields...");
            using var cmd3 =
                pgDataSource.CreateCommand("SELECT field_id, field_label, hectares, soil_type, section_id FROM Fields");
            using var reader3 = await cmd3.ExecuteReaderAsync();

            while (await reader3.ReadAsync())
            {
                int fieldId = reader3.GetInt32(0);
                string fieldName = reader3.GetString(1);
                double hectares = reader3.GetDouble(2);
                string soilType = reader3.GetString(3);
                int sectionId = reader3.GetInt32(4);

                await neoSession.RunAsync(
                    "MERGE (f:Field { field_id: $fId }) SET f.name = $name, f.hectares = $hectares, f.soilType = $soilType",
                    new { fId = fieldId, name = fieldName, hectares = hectares, soilType = soilType }
                );

                await neoSession.RunAsync(@"
                MATCH (f:Field { field_id: $fId })
                MATCH (s:Farm_Section { section_id: $sId })
                MERGE (f)-[:PART_OF]->(s)",
                    new { fId = fieldId, sId = sectionId }
                );
            }

            reader3.Close();


            Console.WriteLine("Migrating Employees...");
            string employeeQuery = @"
                SELECT 
                    e.employee_id, 
                    e.name, 
                    e.role, 
                    e.salary,
                    f.assigned_section_id 
                FROM Employees e
                LEFT JOIN Farmers f ON e.employee_id = f.employee_id";

            using var cmd4 = pgDataSource.CreateCommand(employeeQuery);
            using var reader4 = await cmd4.ExecuteReaderAsync();

            while (await reader4.ReadAsync())
            {
                int empId = reader4.GetInt32(0);
                string name = reader4.GetString(1);
                string role = reader4.GetString(2);
                string salary = reader4.GetInt32(3).ToString() + " EUR";

                // Check if section_id is null (Veterinarians and unassigned employees will be null)
                int? sectionId = reader4.IsDBNull(4) ? null : reader4.GetInt32(4);

                string label = (role.ToLower() == "veterinarian") ? "Employee:Veterinarian" : "Employee:Farmer";

                await neoSession.RunAsync(
                    $"MERGE (e:{label} {{ employee_id: $eId }}) SET e.name = $name, e.role = $role, e.salary = $salary",
                    new { eId = empId, name = name, role = role, salary = salary }
                );

                // 2. If they have a section_id (meaning they are a Farmer), draw the connection line to Farm_Section
                if (sectionId.HasValue)
                {
                    await neoSession.RunAsync(@"
                    MATCH (e:Farmer { employee_id: $eId })
                    MATCH (s:Farm_Section { section_id: $sId })
                    MERGE (e)-[:ASSIGNED_TO]->(s)",
                        new { eId = empId, sId = sectionId.Value }
                    );
                }
            }

            reader4.Close();

            Console.WriteLine("Migrating Crop Planting Cycles...");

            string plantingQuery = @"
    SELECT 
        cycle_id, crop_id, field_id, farmer_id, 
        planted_date, estimated_harvest_date, actual_harvest_date, 
        yield_quantity_tons, status 
    FROM Crop_Planting_Cycles";

            using var cycleCmd = pgDataSource.CreateCommand(plantingQuery);
            using var cycleReader = await cycleCmd.ExecuteReaderAsync();

            while (await cycleReader.ReadAsync())
            {
                int cycleId = cycleReader.GetInt32(0);
                int cropId = cycleReader.GetInt32(1);
                int fieldId = cycleReader.GetInt32(2);
                int farmerId = cycleReader.GetInt32(3);
                string status = cycleReader.GetString(8);

                // 1. Create the base master node for this specific cycle
                await neoSession.RunAsync(@"
        MERGE (cp:CropPlanting { cycle_id: $cId })
        SET cp.status = $status",
                    new { cId = cycleId, status = status }
                );

                // Common baseline links: Every planting event always belongs to a field
                await neoSession.RunAsync(@"
        MATCH (cp:CropPlanting { cycle_id: $cId })
        MATCH (f:Field { field_id: $fieldId })
        MERGE (cp)-[:PLANTED_IN]->(f)",
                    new { cId = cycleId, fieldId = fieldId, farmerId = farmerId }
                );

                // 2. DYNAMIC ROUTING: Branching relationships based on the lifecycle state
                if (status.ToLower() == "growing")
                {
                    string plantedDate = cycleReader.GetDateTime(4).ToString("yyyy-MM-dd");
                    string estHarvestDate = cycleReader.GetDateTime(5).ToString("yyyy-MM-dd");

                    await neoSession.RunAsync(@"
            MATCH (cp:CropPlanting { cycle_id: $cId })
            MATCH (c:Crop { crop_id: $cropId })
            MERGE (cp)-[r:CURRENTLY_GROWING]->(c)
            SET r.planted_date = $pDate, 
                r.estimated_harvest = $estDate",
                        new { cId = cycleId, cropId = cropId, pDate = plantedDate, estDate = estHarvestDate }
                    );
                }
                else if (status.ToLower() == "harvested")
                {
                    DateTime actHarvestDateTime = cycleReader.GetDateTime(6);
                    string actualHarvestDate = actHarvestDateTime.ToString("yyyy-MM-dd");
                    double yieldTons = Convert.ToDouble(cycleReader.GetValue(7));

                    // Compute the season value natively
                    string seasonName = actHarvestDateTime.Month switch
                    {
                        3 or 4 or 5 => "Spring",
                        6 or 7 or 8 => "Summer",
                        9 or 10 or 11 => "Autumn",
                        _ => "Winter"
                    };
                    string seasonProperty = $"{seasonName} {actHarvestDateTime.Year}";

                    await neoSession.RunAsync(@"
            MATCH (cp:CropPlanting { cycle_id: $cId })
            MATCH (c:Crop { crop_id: $cropId })
            MERGE (cp)-[r:HARVESTED_AS]->(c)
            SET r.harvest_date = $actDate, 
                r.yield_quantity_tons = $yield, 
                r.season = $season",
                        new
                        {
                            cId = cycleId, cropId = cropId, actDate = actualHarvestDate, yield = yieldTons,
                            season = seasonProperty
                        }
                    );
                }
            }

            cycleReader.Close();


            Console.WriteLine("Migrating Feed Types...");

            string feedQuery = "SELECT feed_id, feed_name, nutritional_profile, associated_crop_id FROM Feed_Types";
            using var feedCmd = pgDataSource.CreateCommand(feedQuery);
            using var feedReader = await feedCmd.ExecuteReaderAsync();

            while (await feedReader.ReadAsync())
            {
                int feedId = feedReader.GetInt32(0);
                string feedName = feedReader.GetString(1);
                string nutritionalProfile = feedReader.GetString(2);
                int? cycleId = feedReader.IsDBNull(3) ? null : feedReader.GetInt32(3);

                // Create the FeedType node
                await neoSession.RunAsync(
                    "MERGE (ft:FeedType { feed_type_id: $fId }) SET ft.name = $name, ft.category = $category",
                    new { fId = feedId, name = feedName, category = nutritionalProfile }
                );

                // Only draw a provenance line if it came from a real, completed planting cycle
                if (cycleId.HasValue)
                {
                    await neoSession.RunAsync(@"
            MATCH (ft:FeedType { feed_type_id: $ftId })
            MATCH (cp:CropPlanting { cycle_id: $cId })
            WHERE cp.status = 'Harvested'
            MERGE (ft)-[:SOURCED_FROM]->(cp)",
                        new { ftId = feedId, cId = cycleId.Value }
                    );
                }
            }

            feedReader.Close();

            Console.WriteLine("Migrating Livestock and Feed_Consumption logs");

            string livestockQuery = @"
    SELECT 
        l.animal_id, 
        l.species, 
        l.breed,
        l.date_of_birth,
        l.current_section_id,
        fcl.feed_id,
        COALESCE(SUM(fcl.quantity_fed_kg), 0) as total_consumed_kg
    FROM Livestock l
    LEFT JOIN Feed_Consumption_Logs fcl ON l.animal_id = fcl.animal_id
    GROUP BY l.animal_id, l.species, l.breed, l.date_of_birth, l.current_section_id, fcl.feed_id";

            using var animalCmd = pgDataSource.CreateCommand(livestockQuery);
            using var animalReader = await animalCmd.ExecuteReaderAsync();

            while (await animalReader.ReadAsync())
            {
                int animalId = animalReader.GetInt32(0);
                string species = animalReader.GetString(1);
                string breed = animalReader.GetString(2);
                DateTime dateOfBirth = animalReader.GetDateTime(3);
                string birthDate = dateOfBirth.ToString("yyyy-MM-dd");
                int sectionId = animalReader.GetInt32(4);

                int? feedTypeId = animalReader.IsDBNull(5) ? null : animalReader.GetInt32(5);
                double totalConsumed = Convert.ToDouble(animalReader.GetValue(6));

                // Create or locate the Animal node
                await neoSession.RunAsync(@"
        MERGE (a:Animal { animal_id: $aId }) 
        SET a.species = $species, a.breed = $breed, a.date_of_birth = $birthDate",
                    new { aId = animalId, species = species, breed = breed, birthDate = birthDate }
                );

                // Link the Animal to its geographic Farm_Section
                await neoSession.RunAsync(@"
        MATCH (a:Animal { animal_id: $aId })
        MATCH (s:Farm_Section { section_id: $sId })
        MERGE (a)-[:HOUSED_IN]->(s)",
                    new { aId = animalId, sId = sectionId }
                );

                // Draw a single direct relationship with the calculated consumption metrics
                if (feedTypeId.HasValue && totalConsumed > 0)
                {
                    await neoSession.RunAsync(@"
            MATCH (a:Animal { animal_id: $aId })
            MATCH (ft:FeedType { feed_type_id: $ftId })
            MERGE (a)-[r:CONSUMES]->(ft)
            SET r.total_consumed_kg = $kg",
                        new { aId = animalId, ftId = feedTypeId.Value, kg = totalConsumed }
                    );
                }
            }

            animalReader.Close();


            Console.WriteLine("Migrating Vaccinations...");

            string vacQuery =
                "SELECT vaccination_id, animal_id, vaccine_name, date_administered, next_due_date FROM Vaccination_Schedules";

            using var vacCmd = pgDataSource.CreateCommand(vacQuery);
            using var vacReader = await vacCmd.ExecuteReaderAsync();
            while (await vacReader.ReadAsync())
            {
                int animalId = vacReader.GetInt32(1);
                string vaccineName = vacReader.GetString(2);
                string dateAdministered = vacReader.GetDateTime(3).ToString("yyyy-MM-dd");
                string nextDueDate = vacReader.GetDateTime(4).ToString("yyyy-MM-dd");

                // Create the generic master Vaccine node if it doesn't exist
                await neoSession.RunAsync(@"
        MERGE (v:Vaccine { name: $vName })",
                    new { vName = vaccineName }
                );

                await neoSession.RunAsync(@"
        MATCH (a:Animal { animal_id: $aId })
        MATCH (v:Vaccine { name: $vName })
        MERGE (a)-[r:VACCINATED_WITH]->(v)
        SET r.dates_administered = coalesce(r.dates_administered, []) + $dateAdmin,
            r.next_due_dates = coalesce(r.next_due_dates, []) + $nextDue",
                    new
                    {
                        aId = animalId,
                        vName = vaccineName,
                        dateAdmin = dateAdministered,
                        nextDue = nextDueDate
                    }
                );
            }

            vacReader.Close();

            Console.WriteLine("Migrating Medical Records...");

            string medQuery =
                "SELECT record_id, animal_id, veterinarian_id, diagnosis, treatment_administered, checkup_date FROM Medical_Records";

            using var medCmd = pgDataSource.CreateCommand(medQuery);
            using var medReader = await medCmd.ExecuteReaderAsync();
            while (await medReader.ReadAsync())
            {
                int animalId = medReader.GetInt32(1);
                int vetId = medReader.GetInt32(2);
                string diagnosis = medReader.GetString(3);
                string treatment = medReader.GetString(4);
                string checkupDate = medReader.GetDateTime(5).ToString("yyyy-MM-dd HH:mm:ss");

                // Connect the animal directly to the treating veterinarian employee node
                await neoSession.RunAsync(@"
        MATCH (a:Animal { animal_id: $aId })
        MATCH (em:Employee { employee_id: $vetId })
        MERGE (a)-[r:TREATED_BY]->(em)
        SET r.diagnoses = coalesce(r.diagnoses, []) + $diagnosis,
            r.treatments = coalesce(r.treatments, []) + $treatment,
            r.checkup_dates = coalesce(r.checkup_dates, []) + $checkupDate",
                    new
                    {
                        aId = animalId,
                        vetId = vetId,
                        diagnosis = diagnosis,
                        treatment = treatment,
                        checkupDate = checkupDate
                    }
                );
            }

            medReader.Close();

            Console.WriteLine("Migrating Products...");
            string actualProductQuery = "SELECT product_id, product_name, category, storage_location_id FROM Products";

            using var prodCmd = pgDataSource.CreateCommand(actualProductQuery);
            using var prodReader = await prodCmd.ExecuteReaderAsync();
            while (await prodReader.ReadAsync())
            {
                int productId = prodReader.GetInt32(0);
                string productName = prodReader.GetString(1);
                string category = prodReader.GetString(2);
                int storageLocationId = prodReader.GetInt32(3);


                await neoSession.RunAsync(@"
        MERGE (p:Product { product_id: $id })
        SET p.name = $name,
            p.category = $category",
                    new { id = productId, name = productName, category = category }
                );


                await neoSession.RunAsync(@"
        MATCH (p:Product { product_id: $id })
        MATCH (s:Farm_Section { section_id: $locId })
        MERGE (p)-[:STORED_IN]->(s)",
                    new { id = productId, locId = storageLocationId }
                );
            }

            prodReader.Close();

            Console.WriteLine("Migrating Livestock Productions...");

// Group high-frequency logs by animal and product to calculate totals on-the-fly
            string productionQuery = @"
    SELECT 
        animal_id, 
        product_id, 
        SUM(quantity_yielded) as total_yield, 
        MAX(production_date) as last_produced_date
    FROM Livestock_Production_Log
    GROUP BY animal_id, product_id";

            using var prodLogCmd = pgDataSource.CreateCommand(productionQuery);
            using var prodLogReader = await prodLogCmd.ExecuteReaderAsync();
            while (await prodLogReader.ReadAsync())
            {
                int animalId = prodLogReader.GetInt32(0);
                int productId = prodLogReader.GetInt32(1);
                double totalYield = Convert.ToDouble(prodLogReader.GetValue(2));
                string lastDate = prodLogReader.GetDateTime(3).ToString("yyyy-MM-dd HH:mm:ss");

                // Link the Animal node directly to the Product node with aggregated properties
                await neoSession.RunAsync(@"
        MATCH (a:Animal { animal_id: $aId })
        MATCH (p:Product { product_id: $pId })
        MERGE (a)-[r:PRODUCED]->(p)
        SET r.total_quantity_yielded = $yield,
            r.last_production_date = $lastDate",
                    new
                    {
                        aId = animalId,
                        pId = productId,
                        yield = totalYield,
                        lastDate = lastDate
                    }
                );
            }

            prodLogReader.Close();


            Console.WriteLine("Done!");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Something went wrong: {ex.Message}");
        }
        */

        
        Console.WriteLine("Migration loops complete. Initializing validation checks...");

        await DataValidation.RunDataValidationAsync(pgDataSource, neoSession);
        Console.WriteLine("Pipeline complete!");
        
    }
}