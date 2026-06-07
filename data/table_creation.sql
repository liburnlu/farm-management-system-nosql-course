DROP TABLE IF EXISTS Livestock_Production_Log CASCADE;
DROP TABLE IF EXISTS Products CASCADE;
DROP TABLE IF EXISTS Vaccination_Schedules CASCADE;
DROP TABLE IF EXISTS Medical_Records CASCADE;
DROP TABLE IF EXISTS Feed_Consumption_Logs CASCADE;
DROP TABLE IF EXISTS Livestock CASCADE;
DROP TABLE IF EXISTS Feed_Types CASCADE;
DROP TABLE IF EXISTS Crop_Planting_Cycles CASCADE;
DROP TABLE IF EXISTS Crops CASCADE;
DROP TABLE IF EXISTS Farmers CASCADE;
DROP TABLE IF EXISTS Veterinarians CASCADE;
DROP TABLE IF EXISTS Employees CASCADE;
DROP TABLE IF EXISTS Fields CASCADE;
DROP TABLE IF EXISTS Farm_Sections CASCADE;


CREATE TABLE Farm_Sections (
    section_id SERIAL PRIMARY KEY,
    section_name VARCHAR(100) NOT NULL UNIQUE,
    purpose VARCHAR(100) NOT NULL, -- e.g., 'Livestock Housing', 'Crop Cultivation', 'Storage'
    total_hectares DECIMAL(6,2) NOT NULL,
    CONSTRAINT chk_positive_hectares CHECK (total_hectares > 0.00)
);

CREATE TABLE Fields (
    field_id SERIAL PRIMARY KEY,
    section_id INT NOT NULL,
    field_label VARCHAR(50) NOT NULL, -- e.g., 'Plot A-1', 'Row 12'
    hectares DECIMAL(6,2) NOT NULL,
    soil_type VARCHAR(50) NOT NULL, -- e.g., 'Clay Loam', 'Sandy Silt'
    CONSTRAINT fk_fields_section FOREIGN KEY (section_id) REFERENCES Farm_Sections(section_id) ON DELETE CASCADE,
    CONSTRAINT chk_field_hectares CHECK (hectares > 0.00)
);


CREATE TABLE Employees (
    employee_id SERIAL PRIMARY KEY,
    name VARCHAR(150) NOT NULL,
    role VARCHAR(50) NOT NULL, -- Restricted to 'Farmer' or 'Veterinarian'
    salary DECIMAL(10,2) NOT NULL,
    CONSTRAINT chk_positive_salary CHECK (salary >= 0.00)
);

CREATE TABLE Veterinarians (
    employee_id INT PRIMARY KEY,
    license_number VARCHAR(50) NOT NULL UNIQUE,
    specialization VARCHAR(100) NOT NULL, -- e.g., 'Large Mammals', 'Avian Health'
    CONSTRAINT fk_vets_employee FOREIGN KEY (employee_id) REFERENCES Employees(employee_id) ON DELETE CASCADE
);

CREATE TABLE Farmers (
    employee_id INT PRIMARY KEY,
    certification_type VARCHAR(100) NOT NULL, -- e.g., 'Heavy Machinery', 'Pesticide Applicator', 'None'
    shift_type VARCHAR(30) NOT NULL, -- e.g., 'Morning', 'Evening', 'Night'
    assigned_section_id INT,
    CONSTRAINT fk_farmers_employee FOREIGN KEY (employee_id) REFERENCES Employees(employee_id) ON DELETE CASCADE,
    CONSTRAINT fk_farmers_section FOREIGN KEY (assigned_section_id) REFERENCES Farm_Sections(section_id) ON DELETE SET NULL,
    CONSTRAINT chk_valid_shift CHECK (shift_type IN ('Morning', 'Evening', 'Night'))
);


CREATE TABLE Crops (
    crop_id SERIAL PRIMARY KEY,
    crop_name VARCHAR(100) NOT NULL, -- e.g., 'Corn', 'Alfalfa'
    variety VARCHAR(100) NOT NULL, -- e.g., 'Yellow Dent', 'Defoliator Resistant'
    optimal_ph_level DECIMAL(3,1) NOT NULL,
    CONSTRAINT chk_valid_ph CHECK (optimal_ph_level BETWEEN 0.0 AND 14.0)
);

CREATE TABLE Crop_Planting_Cycles (
    cycle_id SERIAL PRIMARY KEY,
    crop_id INT NOT NULL,
    field_id INT NOT NULL,
    farmer_id INT NOT NULL,
    planted_date DATE NOT NULL DEFAULT CURRENT_DATE,
    estimated_harvest_date DATE NOT NULL,
    actual_harvest_date DATE, -- Remains NULL until harvested
    yield_quantity_tons DECIMAL(8,2), -- Metric Tons collected upon harvest
    status VARCHAR(50) NOT NULL DEFAULT 'Sprouting', -- 'Sprouting', 'Matured', 'Harvested', 'Failed'
    CONSTRAINT fk_cycles_crop FOREIGN KEY (crop_id) REFERENCES Crops(crop_id) ON DELETE RESTRICT,
    CONSTRAINT fk_cycles_field FOREIGN KEY (field_id) REFERENCES Fields(field_id) ON DELETE RESTRICT,
    CONSTRAINT fk_cycles_farmer FOREIGN KEY (farmer_id) REFERENCES Farmers(employee_id) ON DELETE RESTRICT,
    CONSTRAINT chk_harvest_dates CHECK (estimated_harvest_date >= planted_date)
);


CREATE TABLE Feed_Types (
    feed_id SERIAL PRIMARY KEY,
    feed_name VARCHAR(100) NOT NULL UNIQUE, -- e.g., 'Silage Mix A', 'Organic Alfalfa Pellets'
    nutritional_profile TEXT NOT NULL,
    current_stock_tons DECIMAL(8,2) NOT NULL,
    associated_crop_id INT, -- Pointing to structural cycle origins if grown internally
    CONSTRAINT fk_feed_crop_source FOREIGN KEY (associated_crop_id) REFERENCES Crop_Planting_Cycles(cycle_id) ON DELETE SET NULL,
    CONSTRAINT chk_feed_stock CHECK (current_stock_tons >= 0.00)
);

CREATE TABLE Livestock (
    animal_id SERIAL PRIMARY KEY,
    species VARCHAR(50) NOT NULL, -- e.g., 'Cow', 'Sheep', 'Pig'
    breed VARCHAR(100) NOT NULL, -- e.g., 'Holstein', 'Angus'
    date_of_birth DATE NOT NULL,
    status VARCHAR(50) NOT NULL DEFAULT 'Active', -- 'Active', 'Quarantined', 'Sick', 'Processing'
    current_section_id INT NOT NULL,
    CONSTRAINT fk_livestock_section FOREIGN KEY (current_section_id) REFERENCES Farm_Sections(section_id) ON DELETE RESTRICT,
    CONSTRAINT chk_birth_date CHECK (date_of_birth <= CURRENT_DATE)
);


CREATE TABLE Feed_Consumption_Logs (
    log_id SERIAL PRIMARY KEY,
    feed_id INT NOT NULL,
    animal_id INT NOT NULL,
    quantity_fed_kg DECIMAL(6,2) NOT NULL,
    timestamp TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT fk_feed_log_type FOREIGN KEY (feed_id) REFERENCES Feed_Types(feed_id) ON DELETE RESTRICT,
    CONSTRAINT fk_feed_log_animal FOREIGN KEY (animal_id) REFERENCES Livestock(animal_id) ON DELETE CASCADE,
    CONSTRAINT chk_fed_qty CHECK (quantity_fed_kg > 0.00)
);

CREATE TABLE Medical_Records (
    record_id SERIAL PRIMARY KEY,
    animal_id INT NOT NULL,
    veterinarian_id INT NOT NULL,
    diagnosis TEXT NOT NULL,
    treatment_administered TEXT NOT NULL,
    checkup_date TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT fk_medical_animal FOREIGN KEY (animal_id) REFERENCES Livestock(animal_id) ON DELETE CASCADE,
    CONSTRAINT fk_medical_vet FOREIGN KEY (veterinarian_id) REFERENCES Veterinarians(employee_id) ON DELETE RESTRICT
);

CREATE TABLE Vaccination_Schedules (
    vaccination_id SERIAL PRIMARY KEY,
    animal_id INT NOT NULL,
    vaccine_name VARCHAR(150) NOT NULL,
    date_administered DATE NOT NULL DEFAULT CURRENT_TIMESTAMP,
    next_due_date DATE NOT NULL,
    CONSTRAINT fk_vaccine_animal FOREIGN KEY (animal_id) REFERENCES Livestock(animal_id) ON DELETE CASCADE,
    CONSTRAINT chk_vaccine_dates CHECK (next_due_date >= date_administered)
);


CREATE TABLE Products (
    product_id SERIAL PRIMARY KEY,
    product_name VARCHAR(100) NOT NULL, -- e.g., 'Raw Bulk Milk', 'Unprocessed Wool'
    category VARCHAR(50) NOT NULL, -- e.g., 'Dairy', 'Textiles', 'Poultry'
    total_stored_quantity DECIMAL(10,2) NOT NULL DEFAULT 0.00,
    storage_location_id INT NOT NULL,
    CONSTRAINT fk_products_storage FOREIGN KEY (storage_location_id) REFERENCES Farm_Sections(section_id) ON DELETE RESTRICT,
    CONSTRAINT chk_stored_qty CHECK (total_stored_quantity >= 0.00)
);

CREATE TABLE Livestock_Production_Log (
    production_id SERIAL PRIMARY KEY,
    animal_id INT NOT NULL,
    product_id INT NOT NULL,
    quantity_yielded DECIMAL(8,2) NOT NULL,
    production_date TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP,
    CONSTRAINT fk_prod_log_animal FOREIGN KEY (animal_id) REFERENCES Livestock(animal_id) ON DELETE CASCADE,
    CONSTRAINT fk_prod_log_pool FOREIGN KEY (product_id) REFERENCES Products(product_id) ON DELETE RESTRICT,
    CONSTRAINT chk_yield_qty CHECK (quantity_yielded > 0.00)
);

