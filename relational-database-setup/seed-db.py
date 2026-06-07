import csv
import psycopg2
from faker import Faker
import random
from datetime import datetime, timedelta
from pathlib import Path

# Initialize Faker
fake = Faker()

DATA_DIR = Path(__file__).resolve().parent.parent / "data" / "imports"


def seed_infrastructure_if_empty(cursor, conn):
    cursor.execute("SELECT COUNT(*) FROM farm_sections")
    if cursor.fetchone()[0] > 0:
        print("[SKIP] Infrastructure data already present.")
        return

    print("--- PHASE 0: LOADING INFRASTRUCTURE FROM CSV ---")

    with open(DATA_DIR / "Farm_Section.csv", newline="", encoding="utf-8") as f:
        for row in csv.DictReader(f):
            cursor.execute(
                """INSERT INTO farm_sections (section_name, purpose, total_hectares)
                   VALUES (%s, %s, %s)""",
                (row["section_name"], row["purpose"], row["total_hectares"]),
            )

    with open(DATA_DIR / "fields.csv", newline="", encoding="utf-8") as f:
        for row in csv.DictReader(f):
            cursor.execute(
                """INSERT INTO fields (section_id, field_label, hectares, soil_type)
                   VALUES (%s, %s, %s, %s)""",
                (row["section_id"], row["field_label"], row["hectares"], row["soil_type"]),
            )

    with open(DATA_DIR / "crops.csv", newline="", encoding="utf-8") as f:
        for row in csv.DictReader(f):
            cursor.execute(
                """INSERT INTO crops (crop_name, variety, optimal_ph_level)
                   VALUES (%s, %s, %s)""",
                (row["crop_name"], row["variety"], row["optimal_ph_level"]),
            )

    with open(DATA_DIR / "products.csv", newline="", encoding="utf-8") as f:
        for row in csv.DictReader(f):
            cursor.execute(
                """INSERT INTO products (product_name, category, total_stored_quantity, storage_location_id)
                   VALUES (%s, %s, %s, %s)""",
                (
                    row["product_name"],
                    row["category"],
                    row["total_stored_quantity"],
                    row["storage_location_id"],
                ),
            )

    conn.commit()
    print("[SUCCESS] Farm sections, fields, crops, and products loaded from CSV.")


# Connect to your local PostgreSQL instance
conn = psycopg2.connect(
    dbname="FarmManagementSystem",
    user="postgres",
    password="postgres",
    host="localhost",
    port="5432"
)
cursor = conn.cursor()

seed_infrastructure_if_empty(cursor, conn)

print("--- PHASE 1: GENERATING LOGICAL WORKFORCE DATA ---")

# Step 1: Idempotency Sweep - Wipe previous workforce data and reset counters to 1
cursor.execute("TRUNCATE TABLE Employees RESTART IDENTITY CASCADE;")

# Define operational sections based on our CSV infrastructure setup
LIVESTOCK_SECTIONS = [1, 2, 6, 7, 8]  # Pastures, Milking Parlor, Swine Facility, Quarantine
CROP_SECTIONS = [3, 4, 5]             # Grain Fields, South Orchard, Delta Flats
# Note: Sections 9 (Warehouse) and 10 (Silos) are excluded from active field worker assignments

# Predefined realistic certifications mapped to appropriate operational environments
crop_certs = ['Heavy Machinery', 'Pesticide Applicator']
livestock_certs = ['Milking Systems', 'None']
shifts = ['Morning', 'Evening', 'Night']

# Predefined attributes for our Veterinarian team
specializations = [
    'Large Mammals (Cattle/Equine)',
    'Small Ruminants (Sheep/Goats)',
    'Swine Medicine',
    'Poultry Health'
]

# --- GENERATE FARMERS (15 Rows) ---
print("Generating 15 Farmers with explicit operational assignments...")
for i in range(15):
    name = fake.name()

    # Determine specialty focus to distribute workers logically
    if i % 2 == 0:
        # Crop focused farmer
        role = 'Farmer'
        salary = round(random.uniform(42000.00, 58000.00), 2)
        cert = random.choice(crop_certs)
        assigned_section = random.choice(CROP_SECTIONS)
    else:
        # Livestock focused farmer
        role = 'Farmer'
        salary = round(random.uniform(38000.00, 52000.00), 2)
        cert = random.choice(livestock_certs)
        # If they handle milking systems, force them into the Milking Parlor (Section 6) or Pastures
        if cert == 'Milking Systems':
            assigned_section = random.choice([1, 2, 6])
        else:
            assigned_section = random.choice(LIVESTOCK_SECTIONS)

    shift = random.choice(shifts)

    # Insert into Base Class (Employees)
    cursor.execute(
        "INSERT INTO Employees (name, role, salary) VALUES (%s, %s, %s) RETURNING employee_id;",
        (name, role, salary)
    )
    employee_id = cursor.fetchone()[0]

    # Insert into Sub Class (Farmers) matching the base ID
    cursor.execute(
        """INSERT INTO Farmers (employee_id, certification_type, shift_type, assigned_section_id)
           VALUES (%s, %s, %s, %s);""",
        (employee_id, cert, shift, assigned_section)
    )

# --- GENERATE VETERINARIANS (5 Rows) ---
print("Generating 5 Veterinarians...")
for _ in range(5):
    name = fake.name()
    salary = round(random.uniform(68000.00, 94000.00), 2)

    # Insert into Base Class (Employees)
    cursor.execute(
        "INSERT INTO Employees (name, role, salary) VALUES (%s, 'Veterinarian', %s) RETURNING employee_id;",
        (name, salary)
    )
    employee_id = cursor.fetchone()[0]

    # Create legal unique license structure and choose a focused field of medicine
    license_num = f"VET-2026-{random.randint(10000, 99999)}"
    spec = random.choice(specializations)

    # Insert into Sub Class (Veterinarians) matching the base ID
    cursor.execute(
        "INSERT INTO Veterinarians (employee_id, license_number, specialization) VALUES (%s, %s, %s);",
        (employee_id, license_num, spec)
    )

# Save changes safely to the database
conn.commit()
print("[SUCCESS] Workforce successfully generated from ID 1 with strict business logic restrictions!")

print("--- PHASE 2 & 3: LIVESTOCK & PLANTING CYCLES (WITH HARVEST DATA) ---")

# Step 1: Clear old data and reset sequences to 1
cursor.execute("TRUNCATE TABLE Livestock RESTART IDENTITY CASCADE;")
cursor.execute("TRUNCATE TABLE Crop_Planting_Cycles RESTART IDENTITY CASCADE;")

# Valid infrastructure mappings
LIVESTOCK_SECTIONS = [1, 2, 6, 7, 8]  # Pastures, Milking Parlor, Swine Facility, Quarantine
ORCHARD_FIELDS = [4, 5]               # Fields inside Section 4 (Apple Grid A, Apple Grid B)
GRAIN_AND_FLATS_FIELDS = [1, 2, 3, 6, 7, 8] # Fields inside Section 3 and Section 5

# Real-world biological mapping for authentic livestock data
animal_catalog = {
    'Cow': ['Holstein', 'Angus', 'Jersey', 'Simmental'],
    'Sheep': ['Merino', 'Dorper', 'Suffolk', 'Awassi'],
    'Goat': ['Saaneen', 'Alpine', 'Boer', 'Toggenburg'],
    'Pig': ['Landrace', 'Berkshire', 'Duroc', 'Yorkshire'],
    'Chicken': ['Rhode Island Red', 'Leghorn', 'Plymouth Rock']
}
species_list = list(animal_catalog.keys())
statuses = ['Active', 'Healthy', 'Quarantined', 'Treatment']

# --- GENERATE LIVESTOCK (500 Rows) ---
print("Generating 500 Livestock records...")
for _ in range(500):
    species = random.choice(species_list)
    breed = random.choice(animal_catalog[species])
    birth_date = fake.date_between(start_date='-4y', end_date='-3m')
    status = random.choice(statuses)

    if status == 'Quarantined':
        assigned_section = 8
    else:
        if species in ['Cow', 'Sheep', 'Goat']:
            assigned_section = random.choice([1, 2, 6])
        elif species == 'Pig':
            assigned_section = 7
        else:
            assigned_section = 1

    cursor.execute(
        """INSERT INTO Livestock (species, breed, date_of_birth, status, current_section_id)
           VALUES (%s, %s, %s, %s, %s);""",
        (species, breed, birth_date, status, assigned_section)
    )

# --- GENERATE CROP PLANTING CYCLES (5000 Rows) ---
print("Generating 5000 Active and Historical Crop Planting Cycles with accurate Harvest tracking...")

for i in range(5000):
    crop_id = random.randint(1, 12)

    # Direct crops to correct field structures
    if crop_id in [11, 12]:
        assigned_field = random.choice(ORCHARD_FIELDS)
    else:
        assigned_field = random.choice(GRAIN_AND_FLATS_FIELDS)

    # Assign a valid farmer_id (1 to 15)
    assigned_farmer_id = random.randint(1, 15)

    # Simulating standard agricultural seasonal timelines
    days_ago = random.randint(10, 180)
    planting_date = datetime.now().date() - timedelta(days=days_ago)

    # Core harvest logic block
    if days_ago > 120:
        status = 'Harvested'
        estimated_harvest_date = planting_date + timedelta(days=105)
        actual_harvest_date = planting_date + timedelta(days=110)
        # Generate a realistic yield in tons (e.g., 3.5 to 15.0 tons per batch)
        yield_quantity_tons = round(random.uniform(3.50, 15.00), 2)
    else:
        status = 'Growing'
        estimated_harvest_date = planting_date + timedelta(days=105)
        actual_harvest_date = None
        yield_quantity_tons = None

    # Inject columns explicitly matching the structural slots in your table constraints
    cursor.execute(
        """INSERT INTO Crop_Planting_Cycles (
               crop_id, field_id, farmer_id, planted_date,
               estimated_harvest_date, actual_harvest_date, yield_quantity_tons, status
           ) VALUES (%s, %s, %s, %s, %s, %s, %s, %s);""",
        (crop_id, assigned_field, assigned_farmer_id, planting_date,
         estimated_harvest_date, actual_harvest_date, yield_quantity_tons, status)
    )

# Commit changes safely
conn.commit()
print("[SUCCESS] Livestock and Crop Planting Cycles fully populated from ID 1 with authentic harvest metrics!")

print("--- PHASE 4: OPERATIONAL LOG PIPELINE (EXACT SCHEMA MATCH) ---")

# Step 1: Idempotency Sweep - Clean tables in reverse dependency order and reset serial sequences
cursor.execute("TRUNCATE TABLE Feed_Consumption_Logs RESTART IDENTITY CASCADE;")
cursor.execute("TRUNCATE TABLE Medical_Records RESTART IDENTITY CASCADE;")
cursor.execute("TRUNCATE TABLE Feed_Types RESTART IDENTITY CASCADE;")
conn.commit()

# Step 2: Dynamically gather existing Foreign Key targets to prevent constraint violations
cursor.execute("SELECT animal_id FROM Livestock;")
livestock_ids = [row[0] for row in cursor.fetchall()]

cursor.execute("SELECT employee_id FROM Veterinarians;")
vet_ids = [row[0] for row in cursor.fetchall()]

cursor.execute("SELECT cycle_id FROM Crop_Planting_Cycles LIMIT 100;")
crop_cycle_ids = [row[0] for row in cursor.fetchall()]

print(f"-> Mapped network context: {len(livestock_ids)} Animals, {len(vet_ids)} Vets, {len(crop_cycle_ids)} Crop Cycles available.")

# Step 3: Seed the empty Feed_Types table with authentic data profiles
print("Seeding the Feed_Types lookup table...")
feed_variants = [
    ('Silage Mix A', 'High Protein corn-base, 12% Crude Fiber', 45.50),
    ('Organic Alfalfa Pellets', '18% Crude Protein, High Calcium formulation', 30.00),
    ('Sweet Corn Chop', 'High Energy carbohydrate processing block', 55.25),
    ('Barley Mash Premium', 'Balanced Rumen nutrition variant', 20.00),
    ('Soybean Cake Extra', 'Concentrated organic amino acids', 42.10)
]

for name, profile, stock in feed_variants:
    # Safely associate with an existing crop cycle if available, otherwise pass None
    crop_source = random.choice(crop_cycle_ids) if crop_cycle_ids else None
    cursor.execute(
        """INSERT INTO Feed_Types (feed_name, nutritional_profile, current_stock_tons, associated_crop_id)
           VALUES (%s, %s, %s, %s);""",
        (name, profile, stock, crop_source)
    )
conn.commit()

# Retrieve the newly generated feed_id primary keys
cursor.execute("SELECT feed_id FROM Feed_Types;")
feed_ids = [row[0] for row in cursor.fetchall()]

# Predefined metadata for medical logs
diagnostics = ['Routine Checkup', 'Mastitis Screen', 'Parasite Prevention', 'Hoof Trimming', 'Respiratory Infection']
medications = ['Penicillin Shot', 'Ivermectin Dewormer', 'Topical Antiseptic', 'Vitamin Complex Supplement']

# --- GENERATE FEED CONSUMPTION LOGS (10,000 Rows) ---
print("Generating 10,000 Feed Consumption Logs...")
for i in range(10000):
    feed_id = random.choice(feed_ids)
    animal_id = random.choice(livestock_ids)

    # Tracked in kilograms as a DECIMAL(6,2) per your DDL constraint
    quantity_fed_kg = round(random.uniform(1.50, 45.00), 2)

    # Spread timestamps realistically over the last 90 days
    timestamp = datetime.now() - timedelta(days=random.randint(0, 90), hours=random.randint(0, 23))

    cursor.execute(
        """INSERT INTO Feed_Consumption_Logs (feed_id, animal_id, quantity_fed_kg, timestamp)
           VALUES (%s, %s, %s, %s);""",
        (feed_id, animal_id, quantity_fed_kg, timestamp)
    )

    if i % 3000 == 0:
        conn.commit()

# --- GENERATE MEDICAL RECORDS (2,000 Rows) ---
print("Generating 2,000 Medical Records...")
for i in range(2000):
    animal_id = random.choice(livestock_ids)
    veterinarian_id = random.choice(vet_ids)

    diagnosis = random.choice(diagnostics)
    treatment = random.choice(medications) if diagnosis != 'Routine Checkup' else 'None'

    # Historical medical timeline mapping
    checkup_date = datetime.now() - timedelta(days=random.randint(0, 150), hours=random.randint(0, 23))

    cursor.execute(
        """INSERT INTO Medical_Records (animal_id, veterinarian_id, diagnosis, treatment_administered, checkup_date)
           VALUES (%s, %s, %s, %s, %s);""",
        (animal_id, veterinarian_id, diagnosis, treatment, checkup_date)
    )

# Final safety commit to save all changes
conn.commit()
print("[SUCCESS] All 10,500 data records successfully written matching your database schema layout perfectly!")

print("--- GENERATING LOGS USING EXISTING PRODUCTS ---")

# Step 1: Safe Reset - Wipe ONLY the transactional log tables, leaving Products untouched
cursor.execute("TRUNCATE TABLE Vaccination_Schedules RESTART IDENTITY CASCADE;")
cursor.execute("TRUNCATE TABLE Livestock_Production_Log RESTART IDENTITY CASCADE;")
conn.commit()

# Step 2: Fetch valid active Foreign Keys from Livestock
cursor.execute("SELECT animal_id, species FROM Livestock;")
livestock_pool = cursor.fetchall()

# Step 3: DYNAMICALLY READ YOUR EXISTING PRODUCTS FROM THE DATABASE
# This reads the IDs you already have so we don't duplicate or delete anything
cursor.execute("SELECT product_id, product_name FROM Products WHERE category IN ('Dairy', 'Textiles', 'Poultry');")
product_map = {row[1]: row[0] for row in cursor.fetchall()}

print(f"-> Successfully mapped your existing product IDs: {product_map}")
print(f"-> Linked Context: {len(livestock_pool)} Active Animals ready for tracking.")

# --- GENERATE VACCINATION SCHEDULES (1,500 Rows) ---
print("\nGenerating 1,500 Vaccination Schedules...")
vaccine_catalog = ['Bovi-Shield GOLD', 'Covexin 8', 'Swinomune', 'Marek\'s Protection Max', 'Brucellosis Strain 19']

for i in range(1500):
    animal_id, species = random.choice(livestock_pool)
    vaccine = random.choice(vaccine_catalog)

    days_ago = random.randint(0, 200)
    date_administered = datetime.now().date() - timedelta(days=days_ago)
    next_due_date = date_administered + timedelta(days=random.choice([90, 180, 365]))

    cursor.execute(
        """INSERT INTO Vaccination_Schedules (animal_id, vaccine_name, date_administered, next_due_date)
           VALUES (%s, %s, %s, %s);""",
        (animal_id, vaccine, date_administered, next_due_date)
    )
    if i % 500 == 0:
        conn.commit()

# --- GENERATE LIVESTOCK PRODUCTION LOGS (3,500 Rows) ---
print("Generating 3,500 Production Logs...")
for i in range(3500):
    animal_id, species = random.choice(livestock_pool)

    # Map logs dynamically to your existing product IDs based on species
    if species == 'Cow' and 'Raw milk of cattle (t)' in product_map:
        product_id = product_map['Raw milk of cattle (t)']
        quantity_yielded = round(random.uniform(12.00, 38.00), 2)
    elif species == 'Sheep' and 'Shorn wool, greasy, including fleece-washed shorn wool (t)' in product_map:
        product_id = product_map['Shorn wool, greasy, including fleece-washed shorn wool (t)']
        quantity_yielded = round(random.uniform(2.50, 6.00), 2)
    elif species == 'Chicken' and 'Hen eggs in shell, fresh (t)' in product_map:
        product_id = product_map['Hen eggs in shell, fresh (t)']
        quantity_yielded = round(random.uniform(0.50, 1.20), 2)
    else:
        # Fallback to any available animal product ID if species names vary
        product_id = random.choice(list(product_map.values())) if product_map else 1
        quantity_yielded = round(random.uniform(1.00, 10.00), 2)

    production_date = datetime.now() - timedelta(days=random.randint(0, 120), hours=random.randint(0, 23))

    cursor.execute(
        """INSERT INTO Livestock_Production_Log (animal_id, product_id, quantity_yielded, production_date)
           VALUES (%s, %s, %s, %s);""",
        (animal_id, product_id, quantity_yielded, production_date)
    )
    if i % 1000 == 0:
        conn.commit()

# Final database save
conn.commit()
print("\n[SUCCESS] Production and vaccination logs generated completely using your existing products!")
