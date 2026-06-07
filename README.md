# Farm Management System — Migration Pipeline

Migrates farm data from PostgreSQL to Neo4j using Docker.

## What it does

1. **PostgreSQL** — creates tables from `data/table_creation.sql`
2. **Python seeder** — loads CSV data and generates test records
3. **.NET app** — migrates data into Neo4j and validates both databases

## Requirements

- Docker Desktop
- Ports `5432`, `7474`, and `7687` free (stop local Postgres / Neo4j Desktop first)

## Run

```powershell
docker compose up --build
```

Full reset (re-run schema + seed from scratch):

```powershell
docker compose down -v
docker compose up --build
```

## Credentials

| Service | Connection | User | Password |
|---------|------------|------|----------|
| PostgreSQL | `localhost:5432` | `postgres` | `postgres` |
| Neo4j | [localhost:7474](http://localhost:7474) / `bolt://localhost:7687` | `neo4j` | `neo4jpassword` |

Database name: `FarmManagementSystem` (Postgres), `neo4j` (Neo4j)

## Project layout

```
data/                      SQL schema + CSV imports
relational-database-setup/ Python seeder
migration-app/             .NET migration + validation
docker-compose.yml         Runs everything
```

## View the graph

Open [http://localhost:7474](http://localhost:7474) or add a **remote connection** in Neo4j Desktop pointing to `neo4j://localhost:7687`.

## Import the dashboard

After the pipeline has run and Neo4j has data:

1. Connect to Docker Neo4j (Browser or Neo4j Desktop remote connection — see above).
2. In Neo4j Browser, open **Dashboards**.
3. Click **Import** and select `data/New_dashboard_2026-06-07.json`.

